using AutoStock.Domain.Common;

namespace AutoStock.Domain.Sales;

public enum SaleStatus { PrecioPorAutorizar, Borrador, Enviada, Aprobada, Facturada, Rechazada, Vencida }
public enum PaymentMethod { Efectivo, Tarjeta, Yappy, Transferencia }
public enum DiscountMode { Pct, Amount }
public enum PriceKind { Normal, Ajuste, Limite, BajoCosto }
public enum RejectReason { Precio, NoNecesita, OtroLugar, Tiempo, Otro }
public enum DocKind { Cotizacion, Factura }
public enum SendChannel { Whatsapp, Correo }
public enum FiscalStatus { SinPac, Pendiente, Enviada, Autorizada, Rechazada }

public sealed record Totals(decimal Gross, decimal Discount, decimal Subtotal, decimal Tax, decimal Total)
{
    /// <summary>Mismo cálculo que la demo (lineTotals): descuento sobre el bruto, ITBMS sobre el subtotal.</summary>
    public static Totals From(IEnumerable<(decimal Qty, decimal Price)> lines, DiscountMode? mode, decimal value, decimal itbmsRate)
    {
        var gross = Money.R2(lines.Sum(l => l.Qty * l.Price));
        var off = value <= 0 || mode is null ? 0 : Money.R2(Math.Min(gross, mode == DiscountMode.Pct ? gross * value / 100 : value));
        var subtotal = Money.R2(gross - off);
        var tax = Money.R2(subtotal * itbmsRate);
        return new Totals(gross, off, subtotal, tax, Money.R2(subtotal + tax));
    }
}

/// <summary>Regla de precio: hasta 15 % y B/.5 por unidad contra el precio general; bajo costo nunca sin aprobación.</summary>
public static class PriceCheck
{
    public static PriceKind Of(decimal price, decimal cost, decimal? listPrice, decimal limitPct, decimal limitAmount)
    {
        if (price < cost) return PriceKind.BajoCosto;
        if (listPrice is not { } list) return PriceKind.Normal;
        var diff = Money.R2(price - list);
        if (diff == 0) return PriceKind.Normal;
        var pct = list == 0 ? 0 : Math.Abs(diff) / list;
        return Math.Abs(diff) > limitAmount || pct > limitPct ? PriceKind.Limite : PriceKind.Ajuste;
    }

    public static bool NeedsApproval(PriceKind k) => k is PriceKind.Limite or PriceKind.BajoCosto;
}

/// <summary>
/// Cotización que se vuelve venta. Un solo registro con id fijo y dos números (C- al cotizar, V- al facturar).
/// Borrador → Enviada → Aprobada (reserva) → Facturada; o Rechazada / Vencida.
/// </summary>
public sealed class SalesDocument : Entity, IAudited
{
    private SalesDocument() { QuoteNumber = Origin = SellerName = ""; }

    public SalesDocument(string quoteNumber, Guid? clientId, string? vehicle, string origin, Actor seller, DateTimeOffset now)
    {
        QuoteNumber = quoteNumber;
        ClientId = clientId;
        Vehicle = vehicle;
        Origin = origin;
        SellerId = seller.Id;
        SellerName = seller.Name;
        CreatedAt = now;
        Status = SaleStatus.Borrador;
    }

    public string QuoteNumber { get; private set; }
    public string? SaleNumber { get; private set; }
    public SaleStatus Status { get; private set; }
    public Guid? ClientId { get; private set; }
    public string? Vehicle { get; private set; }
    public string Origin { get; private set; }
    public Guid? SellerId { get; private set; }
    public string SellerName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public DiscountMode? DiscountMode { get; private set; }
    public decimal DiscountValue { get; private set; }
    public string? DiscountReason { get; private set; }
    public string? DiscountByName { get; private set; }

    public decimal Gross { get; private set; }
    public decimal Discount { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal Tax { get; private set; }
    public decimal Total { get; private set; }

    public string? ShareToken { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset? ValidUntil { get; private set; }
    public Stamp? Approved { get; private set; }
    public DateTimeOffset? ReservedUntil { get; private set; }
    public Stamp? PriceAuthorized { get; private set; }
    public Stamp? Rejected { get; private set; }
    public RejectReason? RejectReason { get; private set; }
    public string? RejectNote { get; private set; }
    public Stamp? Delivered { get; private set; }
    public string? Note { get; private set; }

    public List<SalesLine> Lines { get; private set; } = [];
    public List<Payment> Payments { get; private set; } = [];
    public List<DocumentSend> Sends { get; private set; } = [];
    public List<DocumentView> Views { get; private set; } = [];
    public Invoice? Invoice { get; private set; }

    public string AuditRef => SaleNumber ?? QuoteNumber;
    public string Number => SaleNumber ?? QuoteNumber;

    public IEnumerable<Payment> ActivePayments => Payments.Where(p => p.Rejected is null);
    public decimal Paid => Money.R2(ActivePayments.Sum(p => p.Amount));
    public decimal Verified => Money.R2(ActivePayments.Where(p => p.Verified).Sum(p => p.Amount));
    public bool HasUnverified => ActivePayments.Any(p => !p.Verified);
    public bool IsOpenQuote => Status is SaleStatus.PrecioPorAutorizar or SaleStatus.Borrador or SaleStatus.Enviada;

    /// <summary>Arma o rearma las líneas. Solo antes de enviar (con precio fijo después).</summary>
    public void SetLines(IEnumerable<SalesLine> lines, DiscountMode? mode, decimal value, string? reason, string? discountBy, decimal itbmsRate, bool needsPriceApproval)
    {
        Rule.Ensure(Status is SaleStatus.Borrador or SaleStatus.PrecioPorAutorizar, "venta.no_editable",
            "Solo se cambia una cotización en borrador. Una enviada mantiene su precio hasta que vence.");
        var list = lines.ToList();
        Rule.Ensure(list.Count > 0, "venta.sin_lineas", "La cotización necesita al menos una pieza.");
        Lines.Clear();
        var n = 1;
        foreach (var l in list) { l.Number(Id, n++); Lines.Add(l); }
        DiscountMode = value > 0 ? mode : null;
        DiscountValue = value > 0 ? value : 0;
        DiscountReason = value > 0 ? reason : null;
        DiscountByName = value > 0 ? discountBy : null;
        Recalculate(itbmsRate);
        Status = needsPriceApproval ? SaleStatus.PrecioPorAutorizar : SaleStatus.Borrador;
    }

    public void Recalculate(decimal itbmsRate)
    {
        var t = Totals.From(Lines.Select(l => (l.Qty, l.Price)), DiscountMode, DiscountValue, itbmsRate);
        (Gross, Discount, Subtotal, Tax, Total) = (t.Gross, t.Discount, t.Subtotal, t.Tax, t.Total);
    }

    /// <summary>Administración decide un precio fuera del límite. Si no lo autoriza, vuelve el precio general.</summary>
    public void DecidePrice(bool approve, Actor by, DateTimeOffset now, IReadOnlyDictionary<Guid, decimal> listPrices, decimal itbmsRate)
    {
        Rule.Ensure(Status == SaleStatus.PrecioPorAutorizar, "venta.precio_decidido", "Esta cotización no espera autorización de precio.");
        Status = SaleStatus.Borrador;
        if (approve)
        {
            PriceAuthorized = by.Now(now);
            Note = $"Precio autorizado por {by.Name}.";
            foreach (var l in Lines.Where(l => PriceCheck.NeedsApproval(l.PriceKind))) l.Authorize();
        }
        else
        {
            foreach (var l in Lines.Where(l => l.ProductId is { } pid && listPrices.ContainsKey(pid)))
                l.ResetPrice(listPrices[l.ProductId!.Value]);
            Recalculate(itbmsRate);
            Note = "Precio no autorizado: las piezas volvieron a su precio general.";
        }
    }

    /// <summary>Enviar al cliente: se crea el enlace y, si era borrador, el precio queda fijo durante la vigencia.</summary>
    public void Send(SendChannel channel, string to, Actor by, DateTimeOffset now, int validDays, Func<string> newToken)
    {
        Rule.Ensure(Status is SaleStatus.Borrador or SaleStatus.Enviada, "venta.no_se_envia",
            Status == SaleStatus.PrecioPorAutorizar ? "Un Administrador debe autorizar el precio antes de enviarla." : "Solo se envía una cotización en borrador o enviada.");
        ShareToken ??= newToken();
        if (Status == SaleStatus.Borrador)
        {
            Status = SaleStatus.Enviada;
            SentAt = now;
            ValidUntil = now.AddDays(validDays);
        }
        Sends.Add(new DocumentSend(Id, DocKind.Cotizacion, channel, to, by, now));
    }

    public void Approve(Actor by, DateTimeOffset now, int reserveDays)
    {
        Rule.Ensure(Status is SaleStatus.Borrador or SaleStatus.Enviada, "venta.no_se_aprueba",
            Status == SaleStatus.PrecioPorAutorizar ? "Falta que un Administrador autorice el precio." : "Esta cotización ya no se puede aprobar.");
        Status = SaleStatus.Aprobada;
        Approved = by.Now(now);
        ReservedUntil = now.AddDays(reserveDays);
    }

    /// <summary>Rechazar: con motivo (demanda perdida). Si estaba aprobada, quien llama libera la reserva.</summary>
    public bool Reject(RejectReason reason, string? note, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status is not (SaleStatus.Facturada or SaleStatus.Rechazada), "venta.no_se_rechaza", "Esta venta ya no se puede rechazar.");
        Rule.Ensure(!ActivePayments.Any(), "venta.con_pagos", "Tiene pagos registrados: primero hay que devolverlos o rechazarlos.");
        var hadReservation = Status == SaleStatus.Aprobada;
        Status = SaleStatus.Rechazada;
        Rejected = by.Now(now);
        RejectReason = reason;
        RejectNote = note;
        return hadReservation;
    }

    /// <summary>Vence una enviada que pasó su vigencia o una aprobada sin cobro que pasó la reserva.</summary>
    public (bool Expired, bool HadReservation) TryExpire(DateTimeOffset now)
    {
        if (Status == SaleStatus.Enviada && ValidUntil < now)
        {
            Status = SaleStatus.Vencida;
            Note = "Pasó la vigencia sin respuesta del cliente.";
            return (true, false);
        }
        if (Status == SaleStatus.Aprobada && !ActivePayments.Any() && ReservedUntil < now)
        {
            Status = SaleStatus.Vencida;
            Note = "El cliente no retiró a tiempo: la reserva se liberó.";
            return (true, true);
        }
        return (false, false);
    }

    /// <summary>Cobro de una aprobada, siempre con la caja abierta. Sin crédito: nunca más que el saldo.</summary>
    public void AddPayment(Payment p)
    {
        Rule.Ensure(Status == SaleStatus.Aprobada, "venta.no_aprobada", "Solo se cobra una cotización aprobada.");
        Rule.Ensure(p.Amount > 0, "pago.monto", "El monto del pago debe ser mayor que cero.");
        Rule.Ensure(Paid + p.Amount <= Total + Money.Cent, "venta.sobrepago", $"El pago supera el saldo (B/. {Total - Paid:0.00}).");
        Payments.Add(p);
        Note = null;
    }

    public void VerifyPayments(Actor by, DateTimeOffset now)
    {
        foreach (var p in ActivePayments.Where(p => !p.Verified)) p.Verify(by, now);
    }

    /// <summary>Un Yappy o transferencia que no llegó: se quita y hay que volver a cobrar.</summary>
    public void RejectUnverifiedPayments(Actor by, DateTimeOffset now)
    {
        var pending = ActivePayments.Where(p => !p.Verified).ToList();
        Rule.Ensure(pending.Count > 0, "pago.nada_por_verificar", "No hay pagos por verificar.");
        foreach (var p in pending) p.Reject(by, now);
        Note = $"El pago no llegó (revisó {by.Name}). Hay que volver a cobrar.";
    }

    /// <summary>Entregar y facturar: solo con el pago completo y verificado.</summary>
    public void Deliver(string saleNumber, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == SaleStatus.Aprobada, "venta.no_aprobada", "Solo se entrega una cotización aprobada.");
        Rule.Ensure(!HasUnverified, "venta.pago_sin_verificar", "Hay pagos por verificar (Yappy o transferencia).");
        Rule.Ensure(Verified + Money.Cent >= Total, "venta.saldo_pendiente", $"Falta cobrar B/. {Total - Verified:0.00}.");
        Status = SaleStatus.Facturada;
        SaleNumber = saleNumber;
        Delivered = by.Now(now);
    }

    public Invoice IssueInvoice(string number, string token, DateTimeOffset now, bool hasPac)
    {
        Rule.Ensure(Status == SaleStatus.Facturada && Invoice is null, "factura.no_corresponde", "La factura se emite al entregar.");
        Invoice = new Invoice(Id, number, token, now, hasPac ? FiscalStatus.Pendiente : FiscalStatus.SinPac);
        return Invoice;
    }

    public void SendInvoice(SendChannel channel, string to, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Invoice is not null, "factura.no_existe", "Esta venta no tiene factura.");
        Sends.Add(new DocumentSend(Id, DocKind.Factura, channel, to, by, now));
    }

    public void RecordView(DocKind kind, DateTimeOffset now) => Views.Add(new DocumentView(Id, kind, now));
}

public sealed class SalesLine
{
    private SalesLine() { Description = ""; }

    public SalesLine(Guid? productId, string description, decimal qty, decimal price, decimal cost, decimal? listPrice, PriceKind kind, string? externalRef = null, string? externalSupplier = null)
    {
        ProductId = productId; Description = description; Qty = qty; Price = price; Cost = cost; ListPrice = listPrice; PriceKind = kind;
        ExternalRef = externalRef; ExternalSupplier = externalSupplier;
    }

    public long Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public int LineNo { get; private set; }
    /// <summary>Nulo si es una pieza externa (por pedido): no sale del inventario.</summary>
    public Guid? ProductId { get; private set; }
    public string Description { get; private set; }
    public decimal Qty { get; private set; }
    public decimal Price { get; private set; }
    /// <summary>Foto del costo al cotizar (utilidad real de la venta).</summary>
    public decimal Cost { get; private set; }
    public decimal? ListPrice { get; private set; }
    public PriceKind PriceKind { get; private set; }
    public bool PriceAuthorized { get; private set; }
    /// <summary>Código del proveedor de una pieza externa. Nunca se muestra al cliente.</summary>
    public string? ExternalRef { get; private set; }
    public string? ExternalSupplier { get; private set; }
    /// <summary>De qué grupos y ubicaciones salió al entregar (jsonb).</summary>
    public string? PicksJson { get; set; }

    public decimal LineTotal => Money.R2(Qty * Price);

    internal void Number(Guid documentId, int n) { DocumentId = documentId; LineNo = n; }
    internal void Authorize() => PriceAuthorized = true;
    internal void ResetPrice(decimal list) { Price = list; PriceKind = PriceKind.Normal; }
}

public sealed class Payment : Entity
{
    private Payment() { ReceivedByName = ""; }

    public Payment(PaymentMethod method, decimal amount, string? reference, Guid cashSessionId, Actor by, DateTimeOffset now)
    {
        Method = method;
        Amount = Money.R2(amount);
        Reference = reference;
        CashSessionId = cashSessionId;
        ReceivedById = by.Id;
        ReceivedByName = by.Name;
        ReceivedAt = now;
        // Efectivo y tarjeta se ven al momento; Yappy y transferencia hay que confirmarlos.
        Verified = method is PaymentMethod.Efectivo or PaymentMethod.Tarjeta;
        if (Verified) VerifiedStamp = by.Now(now);
    }

    public Guid DocumentId { get; private set; }
    public Guid CashSessionId { get; private set; }
    public PaymentMethod Method { get; private set; }
    public decimal Amount { get; private set; }
    public string? Reference { get; private set; }
    public Guid? ReceivedById { get; private set; }
    public string ReceivedByName { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public bool Verified { get; private set; }
    public Stamp? VerifiedStamp { get; private set; }
    public Stamp? Rejected { get; private set; }

    internal void Verify(Actor by, DateTimeOffset now) { Verified = true; VerifiedStamp = by.Now(now); }
    internal void Reject(Actor by, DateTimeOffset now) => Rejected = by.Now(now);
}

public sealed class DocumentSend
{
    private DocumentSend() { To = ByName = ""; }

    public DocumentSend(Guid documentId, DocKind kind, SendChannel channel, string to, Actor by, DateTimeOffset at)
    {
        DocumentId = documentId; Kind = kind; Channel = channel; To = to; ById = by.Id; ByName = by.Name; At = at;
    }

    public long Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public DocKind Kind { get; private set; }
    public SendChannel Channel { get; private set; }
    public string To { get; private set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public DateTimeOffset At { get; private set; }
}

public sealed class DocumentView
{
    private DocumentView() { }
    public DocumentView(Guid documentId, DocKind kind, DateTimeOffset at) { DocumentId = documentId; Kind = kind; At = at; }
    public long Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public DocKind Kind { get; private set; }
    public DateTimeOffset At { get; private set; }
}

/// <summary>Factura de una venta entregada: correlativo interno sin huecos + datos del PAC cuando exista.</summary>
public sealed class Invoice : Entity
{
    private Invoice() { Number = Token = ""; }

    public Invoice(Guid documentId, string number, string token, DateTimeOffset issuedAt, FiscalStatus status)
    {
        DocumentId = documentId; Number = number; Token = token; IssuedAt = issuedAt; FiscalStatus = status;
    }

    public Guid DocumentId { get; private set; }
    public string Number { get; private set; }
    /// <summary>Enlace público para que el cliente la vea sin cuenta.</summary>
    public string Token { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public FiscalStatus FiscalStatus { get; private set; }
    public string? Cufe { get; private set; }
    public string? QrUrl { get; private set; }
    public string? PacResponseJson { get; private set; }

    public void SetFiscal(FiscalStatus status, string? cufe, string? qr, string? response)
    {
        FiscalStatus = status; Cufe = cufe; QrUrl = qr; PacResponseJson = response;
    }
}

public enum SpecialOrderStatus { PorAutorizar, Abonado, Solicitado, Recibido, Entregado, Cancelado }

/// <summary>Pieza que no se tiene y se pide al proveedor para un cliente. Abono mínimo 50 % (o aprobación).</summary>
public sealed class SpecialOrder : Entity, IAudited
{
    private SpecialOrder() { Number = Description = CreatedByName = ""; }

    public SpecialOrder(string number, Guid? clientId, string description, Guid? supplierId, decimal price, DateTimeOffset? eta, string? notes, Actor by, DateTimeOffset now)
    {
        Number = number; ClientId = clientId; Description = description; SupplierId = supplierId; Price = Money.R2(price); Eta = eta; Notes = notes;
        CreatedById = by.Id; CreatedByName = by.Name; CreatedAt = now;
        Status = SpecialOrderStatus.Abonado;
    }

    public string Number { get; private set; }
    public Guid? ClientId { get; private set; }
    public string Description { get; private set; }
    public Guid? SupplierId { get; private set; }
    public decimal Price { get; private set; }
    public SpecialOrderStatus Status { get; private set; }
    public DateTimeOffset? Eta { get; set; }
    public string? Notes { get; private set; }
    public Guid? CreatedById { get; private set; }
    public string CreatedByName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Stamp? Notified { get; private set; }
    public Stamp? Decided { get; private set; }
    public List<SpecialOrderPayment> Payments { get; private set; } = [];

    public decimal Deposit => Money.R2(Payments.Sum(p => p.Amount));
    public decimal Balance => Money.R2(Price - Deposit);
    public string AuditRef => Number;

    /// <summary>Con el primer abono: si es menor al mínimo, espera a Administración.</summary>
    public void Open(decimal minDepositPct)
    {
        var below = Deposit < Price * minDepositPct - Money.Cent;
        Status = below ? SpecialOrderStatus.PorAutorizar : SpecialOrderStatus.Abonado;
        Notes = below ? $"Anticipo menor al {minDepositPct:P0}: requiere autorización." : Notes;
    }

    public void AddPayment(SpecialOrderPayment p)
    {
        Rule.Ensure(Status is not (SpecialOrderStatus.Entregado or SpecialOrderStatus.Cancelado), "pedido.cerrado", "Este pedido ya está cerrado.");
        Rule.Ensure(Deposit + p.Amount <= Price + Money.Cent, "pedido.sobrepago", "El pago supera el precio del pedido.");
        Payments.Add(p);
    }

    public void Decide(bool approve, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == SpecialOrderStatus.PorAutorizar, "pedido.decidido", "Este pedido no espera autorización.");
        Status = approve ? SpecialOrderStatus.Abonado : SpecialOrderStatus.Cancelado;
        Notes = approve ? "Anticipo menor al mínimo: aprobado por Administración." : "Rechazado por Administración.";
        Decided = by.Now(now);
    }

    /// <summary>Abonado → solicitado al proveedor → recibido → entregado (con el saldo pagado).</summary>
    public void Advance()
    {
        Status = Status switch
        {
            SpecialOrderStatus.Abonado => SpecialOrderStatus.Solicitado,
            SpecialOrderStatus.Solicitado => SpecialOrderStatus.Recibido,
            SpecialOrderStatus.Recibido when Balance <= Money.Cent => SpecialOrderStatus.Entregado,
            SpecialOrderStatus.Recibido => throw new BusinessRuleException("pedido.saldo", $"Falta cobrar el saldo (B/. {Balance:0.00}) antes de entregar."),
            _ => throw new BusinessRuleException("pedido.no_avanza", "Este pedido no puede avanzar."),
        };
    }

    public void Notify(Actor by, DateTimeOffset now) => Notified = by.Now(now);
}

public sealed class SpecialOrderPayment
{
    private SpecialOrderPayment() { ByName = ""; }

    public SpecialOrderPayment(PaymentMethod method, decimal amount, string? reference, Guid cashSessionId, Actor by, DateTimeOffset now)
    {
        Method = method; Amount = Money.R2(amount); Reference = reference; CashSessionId = cashSessionId; ById = by.Id; ByName = by.Name; At = now;
    }

    public long Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid CashSessionId { get; private set; }
    public PaymentMethod Method { get; private set; }
    public decimal Amount { get; private set; }
    public string? Reference { get; private set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public DateTimeOffset At { get; private set; }
}
