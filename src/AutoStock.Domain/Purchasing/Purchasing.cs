using AutoStock.Domain.Common;

namespace AutoStock.Domain.Purchasing;

public sealed class Supplier : Entity, IAudited
{
    private Supplier() { Code = Name = ""; }
    public Supplier(string code, string name) { Code = code; Name = name.Trim(); IsActive = true; }

    public string Code { get; private set; }
    public string Name { get; set; }
    public string? Contact { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? City { get; set; }
    public int LeadDays { get; set; }
    public string? Terms { get; set; }
    public decimal Rating { get; set; }
    public bool IsActive { get; set; }
    public List<string> Categories { get; set; } = [];
    public string AuditRef => Code;
}

public enum PurchaseStatus { Pendiente, Aprobada, Rechazada, Enviada, Parcial, Recibida }

/// <summary>Orden de compra. Toda compra la aprueba un Administrador (cualquier monto).</summary>
public sealed class PurchaseOrder : Entity, IAudited
{
    private PurchaseOrder() { Number = RequestedByName = ""; }

    public PurchaseOrder(string number, Guid supplierId, string? reason, Actor by, DateTimeOffset now)
    {
        Number = number; SupplierId = supplierId; Reason = reason; RequestedById = by.Id; RequestedByName = by.Name; CreatedAt = now;
        Status = PurchaseStatus.Pendiente;
    }

    public string Number { get; private set; }
    public Guid SupplierId { get; private set; }
    public PurchaseStatus Status { get; private set; }
    public string? Reason { get; private set; }
    public Guid? RequestedById { get; private set; }
    public string RequestedByName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Stamp? Decided { get; private set; }
    public string? DecisionNote { get; private set; }
    public Stamp? Sent { get; private set; }
    public List<PurchaseLine> Lines { get; private set; } = [];

    public decimal Total => Money.R2(Lines.Sum(l => l.Qty * l.Price));
    public string AuditRef => Number;
    public bool IsOpenForReceiving => Status is PurchaseStatus.Enviada or PurchaseStatus.Parcial or PurchaseStatus.Aprobada;

    public void AddLine(Guid productId, decimal qty, decimal price, int? packSize)
    {
        Rule.Ensure(qty > 0 && price >= 0, "compra.linea", "Cantidad y precio deben ser válidos.");
        Rule.Ensure(Lines.All(l => l.ProductId != productId), "compra.repetida", "La pieza ya está en la orden.");
        Lines.Add(new PurchaseLine(Id, productId, qty, price, packSize));
    }

    public void Decide(bool approve, Actor by, DateTimeOffset now, string? note)
    {
        Rule.Ensure(Status == PurchaseStatus.Pendiente, "compra.decidida", $"La orden {Number} ya se decidió.");
        Status = approve ? PurchaseStatus.Aprobada : PurchaseStatus.Rechazada;
        Decided = by.Now(now);
        DecisionNote = note;
    }

    public void MarkSent(Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == PurchaseStatus.Aprobada, "compra.no_aprobada", "Solo se envía una orden aprobada.");
        Status = PurchaseStatus.Enviada;
        Sent = by.Now(now);
    }

    /// <summary>Registra lo recibido (bueno + dañado). Completa → recibida; si falta → parcial.</summary>
    public void Receive(Guid productId, decimal qty)
    {
        Rule.Ensure(IsOpenForReceiving, "compra.no_recibe", $"La orden {Number} no está abierta para recibir.");
        var line = Lines.FirstOrDefault(l => l.ProductId == productId)
            ?? throw new BusinessRuleException("compra.pieza", "Esa pieza no está en la orden.");
        line.AddReceived(qty);
        Status = Lines.All(l => l.Received >= l.Qty) ? PurchaseStatus.Recibida : PurchaseStatus.Parcial;
    }
}

public sealed class PurchaseLine
{
    private PurchaseLine() { }
    public PurchaseLine(Guid orderId, Guid productId, decimal qty, decimal price, int? packSize)
    {
        OrderId = orderId; ProductId = productId; Qty = qty; Price = price; PackSize = packSize;
    }

    public long Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Qty { get; private set; }
    public decimal Price { get; private set; }
    public decimal Received { get; private set; }
    public int? PackSize { get; private set; }
    public decimal Pending => Math.Max(0, Qty - Received);
    internal void AddReceived(decimal qty) => Received += qty;
}
