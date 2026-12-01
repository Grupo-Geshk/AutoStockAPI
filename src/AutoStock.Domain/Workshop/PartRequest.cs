using AutoStock.Domain.Common;

namespace AutoStock.Domain.Workshop;

public enum PartRequestStatus { PendienteAprobacion, Solicitada, Reservada, Entregada, Instalada, Devuelta, Rechazada }

/// <summary>
/// Pieza pedida por el Taller para una orden de trabajo (OT).
/// Pide aprobación si la pieza es especial o la OT acumula el umbral (B/.100). Dividir no lo evita:
/// el acumulado se calcula en el servidor por OT.
/// </summary>
public sealed class PartRequest : Entity, IAudited
{
    private PartRequest() { Number = WorkOrder = MechanicName = ""; }

    public PartRequest(string number, string workOrder, string? vehicle, Actor mechanic, Guid productId, decimal qty, decimal unitCost, decimal orderCostBefore, bool special, decimal threshold, DateTimeOffset now, string? autoclientRef = null)
    {
        Number = number; WorkOrder = workOrder.Trim().ToUpperInvariant(); Vehicle = vehicle; MechanicId = mechanic.Id; MechanicName = mechanic.Name;
        ProductId = productId; Qty = qty; UnitCost = unitCost; OrderCostBefore = orderCostBefore; CreatedAt = now; AutoclientRef = autoclientRef;
        var needs = special || orderCostBefore + unitCost * qty >= threshold;
        Status = needs ? PartRequestStatus.PendienteAprobacion : PartRequestStatus.Solicitada;
        Note = special ? "Pieza especial" : needs ? $"Supera B/.{threshold:0} acumulado" : null;
    }

    public string Number { get; private set; }
    public string WorkOrder { get; private set; }
    public string? Vehicle { get; private set; }
    public Guid? MechanicId { get; private set; }
    public string MechanicName { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Qty { get; private set; }
    public decimal UnitCost { get; private set; }
    public decimal OrderCostBefore { get; private set; }
    public PartRequestStatus Status { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? AutoclientRef { get; private set; }
    public Stamp? Decided { get; private set; }
    public string? DecisionNote { get; private set; }
    public Stamp? Reserved { get; private set; }
    public Stamp? Delivered { get; private set; }
    public Stamp? Installed { get; private set; }
    public Stamp? Returned { get; private set; }
    public string? PicksJson { get; set; }

    public decimal Cost => Money.R2(UnitCost * Qty);
    public bool CountsForOrder => Status is not (PartRequestStatus.Devuelta or PartRequestStatus.Rechazada);
    public string AuditRef => $"{Number} · {WorkOrder}";

    public void Decide(bool approve, Actor by, DateTimeOffset now, string? note)
    {
        Rule.Ensure(Status == PartRequestStatus.PendienteAprobacion, "taller.decidida", "Esta solicitud no espera aprobación.");
        Status = approve ? PartRequestStatus.Solicitada : PartRequestStatus.Rechazada;
        Decided = by.Now(now);
        DecisionNote = note;
    }

    public void MarkReserved(Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == PartRequestStatus.Solicitada, "taller.no_solicitada", "Solo se aparta una solicitud lista.");
        Status = PartRequestStatus.Reservada;
        Reserved = by.Now(now);
    }

    public void MarkDelivered(Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == PartRequestStatus.Reservada, "taller.no_reservada", "Primero hay que apartar la pieza.");
        Status = PartRequestStatus.Entregada;
        Delivered = by.Now(now);
    }

    /// <summary>Instalar no vuelve a tocar el inventario.</summary>
    public void MarkInstalled(Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == PartRequestStatus.Entregada, "taller.no_entregada", "Solo se instala una pieza entregada.");
        Status = PartRequestStatus.Instalada;
        Installed = by.Now(now);
    }

    /// <summary>Devuelta sin usar: entra a Cuarentena hasta inspección.</summary>
    public void MarkReturned(Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == PartRequestStatus.Entregada, "taller.no_entregada", "Solo se devuelve una pieza entregada sin instalar.");
        Status = PartRequestStatus.Devuelta;
        Returned = by.Now(now);
    }
}
