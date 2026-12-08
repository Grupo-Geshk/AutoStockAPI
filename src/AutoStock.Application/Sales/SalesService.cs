using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Cash;
using AutoStock.Domain.Clients;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Sales;

// ---- Entradas -------------------------------------------------------------------------------

public sealed record LineInput(Guid? ProductId, decimal Qty, decimal? Price, string? Description, string? ExternalRef, string? ExternalSupplier, decimal? ExternalCost);
public sealed record DiscountInput(DiscountMode Mode, decimal Value, string? Reason);
public sealed record SaveQuoteInput(Guid? ClientId, string? Vehicle, string? Origin, List<LineInput> Lines, DiscountInput? Discount);
public sealed record SendInput(SendChannel Channel, string To);
public sealed record RejectInput(RejectReason Reason, string? Note);
public sealed record PaymentInput(PaymentMethod Method, decimal Amount, string? Reference);
public sealed record ChargeInput(List<PaymentInput> Payments);
public sealed record DeliverInput(Dictionary<int, List<PickInput>>? Picks);

// ---- Salidas --------------------------------------------------------------------------------

public sealed record SaleLineDto(int LineNo, Guid? ProductId, string? Key, string Description, string? Brand, decimal Qty, decimal Price, decimal LineTotal,
    decimal? Cost, decimal? ListPrice, PriceKind PriceKind, bool PriceAuthorized, string? ExternalRef, string? ExternalSupplier);
public sealed record PaymentDto(Guid Id, PaymentMethod Method, decimal Amount, string? Reference, DateTimeOffset At, string By, bool Verified, string? VerifiedBy, bool Rejected);
public sealed record SendDto(DocKind Kind, SendChannel Channel, string To, string By, DateTimeOffset At);
public sealed record InvoiceDto(string Number, string Token, DateTimeOffset IssuedAt, FiscalStatus FiscalStatus, string? Cufe, string Url);
public sealed record SaleDto(Guid Id, string Number, string QuoteNumber, string? SaleNumber, SaleStatus Status, string PayStage, Guid? ClientId, string? ClientName, string? Vehicle,
    string Origin, string Seller, DateTimeOffset CreatedAt, decimal Gross, decimal Discount, DiscountMode? DiscountMode, decimal DiscountValue, string? DiscountReason,
    decimal Subtotal, decimal Tax, decimal Total, decimal Paid, decimal Verified, decimal Balance, decimal? Cost, decimal? Margin,
    DateTimeOffset? SentAt, DateTimeOffset? ValidUntil, DateTimeOffset? ApprovedAt, string? ApprovedBy, DateTimeOffset? ReservedUntil,
    string? PriceAuthorizedBy, RejectReason? RejectReason, string? RejectNote, DateTimeOffset? DeliveredAt, string? DeliveredBy, string? Note,
    string? ShareUrl, int Views, List<SaleLineDto> Lines, List<PaymentDto> Payments, List<SendDto> Sends, InvoiceDto? Invoice);
public sealed record SaleListItem(Guid Id, string Number, SaleStatus Status, string? ClientName, string Seller, DateTimeOffset CreatedAt, decimal Total, decimal Paid, string PayStage);
public sealed record Shortage(Guid ProductId, string Key, decimal Need, decimal Have);

/// <summary>Ciclo de una cotización hasta la factura. Toda acción que toca stock o dinero va en una transacción.</summary>
public sealed class SalesService(IAppDbContext db, StockEngine stock, IUnitOfWork uow, ISequenceService seq, ITokenService tokens,
    IFiscalProvider fiscal, ICurrentUser me, IClock clock, AppOptions app)
{
    // ---- Consultas ----------------------------------------------------------------------------

    public async Task<Page<SaleListItem>> ListAsync(SaleStatus? status, string? q, int skip, int take, CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        var query = db.Sales.AsNoTracking().Include(s => s.Payments).AsQueryable();
        if (status is { } st) query = query.Where(s => s.Status == st);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(s => s.QuoteNumber.Contains(q) || (s.SaleNumber != null && s.SaleNumber.Contains(q)));
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(s => s.CreatedAt).Skip(skip).Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);
        var clients = await ClientNamesAsync(rows.Select(r => r.ClientId), ct);
        return new Page<SaleListItem>([.. rows.Select(s => new SaleListItem(s.Id, s.Number, s.Status, s.ClientId is { } c ? clients.GetValueOrDefault(c) : null,
            s.SellerName, s.CreatedAt, s.Total, s.Paid, PayStage(s)))], total, skip, take);
    }

    /// <summary>Ventas y cotizaciones completas (con líneas y pagos) de los últimos días, más todas las abiertas.</summary>
    public async Task<List<SaleDto>> FullListAsync(int days, CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        var since = clock.Now.AddDays(-Math.Clamp(days, 1, 730));
        var open = new[] { SaleStatus.PrecioPorAutorizar, SaleStatus.Borrador, SaleStatus.Enviada, SaleStatus.Aprobada };
        var rows = await db.Sales.AsNoTracking().Include(s => s.Lines).Include(s => s.Payments).Include(s => s.Sends).Include(s => s.Invoice).AsSplitQuery()
            .Where(s => s.CreatedAt >= since || open.Contains(s.Status)).OrderByDescending(s => s.CreatedAt).ToListAsync(ct);
        var list = new List<SaleDto>(rows.Count);
        foreach (var s in rows) list.Add(await ToDtoAsync(s, ct));
        return list;
    }

    public async Task<SaleDto> GetAsync(Guid id, CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        var s = await LoadAsync(id, ct, track: false);
        return await ToDtoAsync(s, ct);
    }

    // ---- Cotizar ------------------------------------------------------------------------------

    /// <summary>Nueva cotización. Si un precio pasa el límite o queda bajo costo y quien cotiza no aprueba, espera autorización.</summary>
    public Task<SaleDto> CreateAsync(SaveQuoteInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        await EnsureClientAsync(input.ClientId, ct);
        var doc = new SalesDocument(await seq.NextAsync(Seq.Cotizacion, ct), input.ClientId, input.Vehicle, input.Origin ?? "Mostrador", me.Actor, clock.Now);
        await ApplyLinesAsync(doc, input, ct);
        db.Sales.Add(doc);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    /// <summary>Cambia una cotización en borrador (agregar o quitar piezas, precios, descuento).</summary>
    public Task<SaleDto> UpdateAsync(Guid id, SaveQuoteInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var doc = await LoadAsync(id, ct);
        await EnsureClientAsync(input.ClientId, ct);
        Rule.Ensure(doc.ClientId == input.ClientId || doc.Status == SaleStatus.Borrador, "venta.cliente", "No se cambia el cliente de una cotización enviada.");
        db.SalesLines.RemoveRange(doc.Lines);
        await ApplyLinesAsync(doc, input, ct);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    private async Task ApplyLinesAsync(SalesDocument doc, SaveQuoteInput input, CancellationToken ct)
    {
        var rules = await db.RulesAsync(ct);
        var itbms = await db.ItbmsAsync(ct);
        var ids = input.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var lines = new List<SalesLine>();
        foreach (var l in input.Lines)
        {
            if (l.ProductId is { } pid)
            {
                var p = products.GetValueOrDefault(pid) ?? throw Rule.NotFound("pieza", "Una de las piezas no existe.");
                Rule.Ensure(p.Status == Domain.Catalog.ProductStatus.Activo, "pieza.no_activa", $"{p.Key} no se puede cotizar: le falta precio o está inactiva.");
                p.EnsureQty(l.Qty);
                var price = Money.R2(l.Price ?? p.Price);
                Rule.Ensure(price > 0, "venta.precio", $"{p.Key} necesita precio.");
                if (price != p.Price) Guard.Require(me, Permission.AjustarPrecio);
                var kind = PriceCheck.Of(price, p.Cost, p.Price, rules.PriceLimitPct, rules.PriceLimitAmount);
                lines.Add(new SalesLine(p.Id, $"{p.Name}{(p.Brand is null ? "" : $" · {p.Brand}")}", l.Qty, price, p.Cost, p.Price, kind));
            }
            else
            {
                // Pieza externa (por pedido): no sale del inventario; el código del proveedor nunca se muestra al cliente
                Rule.Ensure(!string.IsNullOrWhiteSpace(l.Description), "venta.externa", "Describe la pieza externa.");
                Rule.Ensure(l.Qty > 0 && l.Price is > 0, "venta.externa", "La pieza externa necesita cantidad y precio.");
                var cost = Money.R2(l.ExternalCost ?? 0);
                var kind = l.Price < cost ? PriceKind.BajoCosto : PriceKind.Normal;
                lines.Add(new SalesLine(null, l.Description!.Trim(), l.Qty, Money.R2(l.Price!.Value), cost, null, kind, l.ExternalRef, l.ExternalSupplier));
            }
        }

        if (input.Discount is { Value: > 0 }) Guard.Require(me, Permission.DescuentoEspecial);
        var needs = lines.Any(l => PriceCheck.NeedsApproval(l.PriceKind)) && !me.Can(Permission.Aprobar);
        doc.SetLines(lines, input.Discount?.Mode, input.Discount?.Value ?? 0, input.Discount?.Reason, input.Discount is { Value: > 0 } ? me.Actor.Name : null, itbms, needs);

        // Cualquier solicitud de precio anterior de esta cotización ya no aplica
        foreach (var old in await db.Approvals.Where(a => a.SubjectId == doc.Id && a.Kind == ApprovalKind.Precio && a.Status == ApprovalStatus.Pendiente).ToListAsync(ct))
            old.Withdraw(clock.Now);
        if (needs)
            db.RequestApproval(ApprovalKind.Precio, doc.Id, doc.QuoteNumber, $"Precio fuera del límite en {doc.QuoteNumber}", doc.Total, me.Actor, clock.Now,
                lines.Where(l => PriceCheck.NeedsApproval(l.PriceKind)).Select(l => l.PriceKind == PriceKind.BajoCosto ? "bajo_costo" : "limite").Distinct());
    }

    // ---- Enviar, aprobar, rechazar ------------------------------------------------------------

    public Task<SaleDto> SendAsync(Guid id, SendInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var doc = await LoadAsync(id, ct);
        var rules = await db.RulesAsync(ct);
        doc.Send(input.Channel, input.To, me.Actor, clock.Now, rules.QuoteValidDays, tokens.NewOpaqueToken);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    /// <summary>El cliente aceptó: se aparta el stock (baja lo disponible, no lo físico).</summary>
    public Task<SaleDto> ApproveAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var doc = await LoadAsync(id, ct);
        var rules = await db.RulesAsync(ct);
        var need = doc.Lines.Where(l => l.ProductId is not null).GroupBy(l => l.ProductId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Qty));
        await stock.LockAsync(need.Keys, ct);
        var shortages = new List<Shortage>();
        var states = new List<(StockState S, decimal Qty)>();
        foreach (var (pid, qty) in need)
        {
            var s = await stock.LoadAsync(pid, ct, lockRow: false);
            if (s.AvailableCounter < qty) shortages.Add(new Shortage(pid, s.Product.Key, qty, s.AvailableCounter));
            states.Add((s, qty));
        }
        if (shortages.Count > 0)
            throw new BusinessRuleException("stock.insuficiente", "No alcanza: " + string.Join(", ", shortages.Select(x => $"{x.Key} (hay {x.Have:0.###}, se piden {x.Need:0.###})")));
        doc.Approve(me.Actor, clock.Now, rules.QuoteReserveDays);
        foreach (var (s, qty) in states)
            stock.Reserve(s, qty, ReservationKind.Venta, doc.Id, doc.QuoteNumber, me.Actor, doc.ReservedUntil);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    public Task<SaleDto> RejectAsync(Guid id, RejectInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var doc = await LoadAsync(id, ct);
        var hadReservation = doc.Reject(input.Reason, input.Note, me.Actor, clock.Now);
        if (hadReservation) await ReleaseAsync(doc, "Cotización rechazada", ct);
        foreach (var a in await db.Approvals.Where(a => a.SubjectId == doc.Id && a.Status == ApprovalStatus.Pendiente).ToListAsync(ct)) a.Withdraw(clock.Now);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    private async Task ReleaseAsync(SalesDocument doc, string? reason, CancellationToken ct)
    {
        var ids = doc.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).Distinct().ToList();
        await stock.LockAsync(ids, ct);
        foreach (var pid in ids)
        {
            var s = await stock.LoadAsync(pid, ct, lockRow: false);
            stock.Release(s, doc.Id, reason, me.Actor);
        }
    }

    /// <summary>Vence cotizaciones y reservas. Lo corre una tarea programada cada 15 minutos.</summary>
    public async Task<int> ExpireAsync(CancellationToken ct)
    {
        var now = clock.Now;
        var ids = await db.Sales.Where(s => (s.Status == SaleStatus.Enviada && s.ValidUntil < now)
                                         || (s.Status == SaleStatus.Aprobada && s.ReservedUntil < now && !s.Payments.Any(p => p.Rejected == null)))
            .Select(s => s.Id).ToListAsync(ct);
        foreach (var id in ids)
            await uow.InTransactionAsync(async () =>
            {
                var doc = await LoadAsync(id, ct);
                var (expired, hadReservation) = doc.TryExpire(clock.Now);
                if (expired && hadReservation) await ReleaseAsync(doc, "Reserva vencida", ct);
                await db.SaveChangesAsync(ct);
            }, ct);
        return ids.Count;
    }

    // ---- Cobrar y entregar --------------------------------------------------------------------

    /// <summary>Cobro con la caja abierta. Yappy y transferencia quedan por verificar: sin verificar no se entrega.</summary>
    public Task<SaleDto> ChargeAsync(Guid id, ChargeInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        Rule.Ensure(input.Payments.Count > 0, "pago.vacio", "Indica al menos un pago.");
        var doc = await LoadAsync(id, ct);
        var session = await OpenSessionAsync(ct);
        foreach (var p in input.Payments)
            doc.AddPayment(new Payment(p.Method, p.Amount, p.Reference, session.Id, me.Actor, clock.Now));
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    public Task<SaleDto> VerifyPaymentsAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        var doc = await LoadAsync(id, ct);
        doc.VerifyPayments(me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    public Task<SaleDto> RejectPaymentsAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        var doc = await LoadAsync(id, ct);
        doc.RejectUnverifiedPayments(me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    /// <summary>
    /// Entregar y facturar: pago completo y verificado. Se libera la reserva, sale del inventario
    /// (de la zona Principal, lo que llegó primero si nadie eligió) y se emite la factura.
    /// </summary>
    public Task<SaleDto> DeliverAsync(Guid id, DeliverInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var doc = await LoadAsync(id, ct);
        var ids = doc.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).Distinct().ToList();
        await stock.LockAsync(ids, ct);
        var states = new Dictionary<Guid, StockState>();
        foreach (var pid in ids)
        {
            var s = await stock.LoadAsync(pid, ct, lockRow: false);
            stock.Release(s, doc.Id, null, me.Actor);
            states[pid] = s;
        }

        doc.Deliver(await seq.NextAsync(Seq.Venta, ct), me.Actor, clock.Now);

        foreach (var l in doc.Lines.Where(l => l.ProductId is not null))
        {
            var s = states[l.ProductId!.Value];
            Rule.Ensure(s.AvailableCounter >= l.Qty, "stock.insuficiente", $"{s.Product.Key}: no hay suficiente disponible para entregar.");
            var chosen = input.Picks?.GetValueOrDefault(l.LineNo);
            var picks = stock.Resolve(s, l.Qty, chosen, ZoneCode.A);
            var suggested = chosen is { Count: > 0 } ? stock.Suggest(s, l.Qty, ZoneCode.A) : picks;
            var outOfOrder = chosen is { Count: > 0 } && !SamePicks(picks, suggested);
            stock.TakeOut(s, picks, MovementType.Salida, UnitStatus.Vendida, me.Actor, doc.SaleNumber!,
                StockEngine.PicksNote(picks) + (outOfOrder ? " · se eligió fuera del orden de llegada" : ""));
            l.PicksJson = Json.Write(picks);
        }

        var invoice = doc.IssueInvoice(await seq.NextAsync(Seq.Factura, ct), tokens.NewOpaqueToken(), clock.Now, fiscal.IsConfigured);
        db.Invoices.Add(invoice);
        if (fiscal.IsConfigured) db.Enqueue("factura.emitir", new { invoiceId = invoice.Id }, clock.Now);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    private static bool SamePicks(List<Pick> a, List<Pick> b) =>
        a.Select(p => $"{p.LotId}|{p.Code}|{p.Qty}").Order().SequenceEqual(b.Select(p => $"{p.LotId}|{p.Code}|{p.Qty}").Order());

    public Task<SaleDto> SendInvoiceAsync(Guid id, SendInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var doc = await LoadAsync(id, ct);
        doc.SendInvoice(input.Channel, input.To, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(doc, ct);
    }, ct);

    // ---- Apoyo ------------------------------------------------------------------------------

    internal async Task<SalesDocument> LoadAsync(Guid id, CancellationToken ct, bool track = true)
    {
        var q = db.Sales.Include(s => s.Lines).Include(s => s.Payments).Include(s => s.Sends).Include(s => s.Invoice).AsSplitQuery();
        if (!track) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw Rule.NotFound("venta", "No existe esa cotización o venta.");
    }

    private async Task<CashSession> OpenSessionAsync(CancellationToken ct) =>
        await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Abierta, ct)
        ?? throw new BusinessRuleException("caja.cerrada", "Abre la caja para cobrar.");

    private async Task EnsureClientAsync(Guid? clientId, CancellationToken ct)
    {
        if (clientId is { } cid) Rule.Ensure(await db.Clients.AnyAsync(c => c.Id == cid, ct), "cliente.no_existe", "No existe ese cliente.");
    }

    private async Task<Dictionary<Guid, string>> ClientNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var list = ids.Where(x => x is not null).Select(x => x!.Value).Distinct().ToList();
        return await db.Clients.AsNoTracking().Where(c => list.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    public static string PayStage(SalesDocument s) =>
        s.Status != SaleStatus.Aprobada ? "" : s.HasUnverified ? "por_verificar" : s.Verified + Money.Cent >= s.Total ? "pagada" : "por_cobrar";

    internal async Task<SaleDto> ToDtoAsync(SalesDocument s, CancellationToken ct)
    {
        var costs = me.Can(Permission.VerCostos);
        var ids = s.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => new { p.Key, p.Brand }, ct);
        var client = s.ClientId is { } cid ? await db.Clients.AsNoTracking().Where(c => c.Id == cid).Select(c => c.Name).FirstOrDefaultAsync(ct) : null;
        var views = await db.DocumentViews.CountAsync(v => v.DocumentId == s.Id, ct);
        var cost = Money.R2(s.Lines.Sum(l => l.Cost * l.Qty));
        var baseUrl = app.PublicBaseUrl.TrimEnd('/');
        return new SaleDto(s.Id, s.Number, s.QuoteNumber, s.SaleNumber, s.Status, PayStage(s), s.ClientId, client, s.Vehicle, s.Origin, s.SellerName, s.CreatedAt,
            s.Gross, s.Discount, s.DiscountMode, s.DiscountValue, s.DiscountReason, s.Subtotal, s.Tax, s.Total, s.Paid, s.Verified, Money.R2(s.Total - s.Paid),
            costs ? cost : null, costs ? Money.R2(s.Subtotal - cost) : null,
            s.SentAt, s.ValidUntil, s.Approved?.At, s.Approved?.ByName, s.ReservedUntil, s.PriceAuthorized?.ByName, s.RejectReason, s.RejectNote,
            s.Delivered?.At, s.Delivered?.ByName, s.Note,
            s.ShareToken is null ? null : $"{baseUrl}/cotizacion/{s.ShareToken}", views,
            [.. s.Lines.OrderBy(l => l.LineNo).Select(l => new SaleLineDto(l.LineNo, l.ProductId, l.ProductId is { } p ? products.GetValueOrDefault(p)?.Key : null,
                l.Description, l.ProductId is { } p2 ? products.GetValueOrDefault(p2)?.Brand : null, l.Qty, l.Price, l.LineTotal,
                costs ? l.Cost : null, l.ListPrice, l.PriceKind, l.PriceAuthorized, l.ExternalRef, l.ExternalSupplier))],
            [.. s.Payments.OrderBy(p => p.ReceivedAt).Select(p => new PaymentDto(p.Id, p.Method, p.Amount, p.Reference, p.ReceivedAt, p.ReceivedByName, p.Verified,
                p.VerifiedStamp?.ByName, p.Rejected is not null))],
            [.. s.Sends.OrderByDescending(x => x.At).Select(x => new SendDto(x.Kind, x.Channel, x.To, x.ByName, x.At))],
            s.Invoice is { } inv ? new InvoiceDto(inv.Number, inv.Token, inv.IssuedAt, inv.FiscalStatus, inv.Cufe, $"{baseUrl}/factura/{inv.Token}") : null);
    }
}
