using AutoStock.Domain.Common;
using AutoStock.Domain.Settings;

namespace AutoStock.Domain.Inventory;

public enum LotOrigin { Compra, Devolucion, Ajuste, Inicial, Garantia }

/// <summary>
/// Grupo (lote): cada entrada al inventario. Recuerda de qué documento viene, a qué costo entró
/// y cuánto queda en cada ubicación. Las existencias de una pieza son la suma de sus grupos.
/// </summary>
public sealed class Lot : Entity, IAudited
{
    private Lot() { Number = ReceivedByName = ""; }

    public Lot(string number, Guid productId, LotOrigin origin, decimal unitCost, Actor by, DateTimeOffset now,
        Guid? purchaseOrderId = null, Guid? supplierId = null, string? sourceRef = null)
    {
        Number = number;
        ProductId = productId;
        Origin = origin;
        UnitCost = unitCost;
        ReceivedById = by.Id;
        ReceivedByName = by.Name;
        ReceivedAt = now;
        PurchaseOrderId = purchaseOrderId;
        SupplierId = supplierId;
        SourceRef = sourceRef;
    }

    public string Number { get; private set; }
    public Guid ProductId { get; private set; }
    public LotOrigin Origin { get; private set; }
    public Guid? PurchaseOrderId { get; private set; }
    public Guid? SupplierId { get; private set; }
    public string? SourceRef { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public Guid? ReceivedById { get; private set; }
    public string ReceivedByName { get; private set; }
    public decimal UnitCost { get; private set; }
    public decimal QtyIn { get; private set; }
    /// <summary>Quién trajo la mercancía (chofer, camión).</summary>
    public string? DeliveredBy { get; set; }
    public string? SupplierInvoice { get; set; }
    /// <summary>Unidades por paquete, si viene empacada.</summary>
    public int? PackSize { get; set; }
    public int UnitsCreated { get; private set; }

    public List<LotPlace> Places { get; private set; } = [];

    public string AuditRef => Number;

    public decimal QtyAt(string code) => Places.FirstOrDefault(p => p.Code == code)?.Qty ?? 0;

    public void Add(string code, decimal qty, bool countsAsIn)
    {
        var zone = Locations.ZoneOf(code);
        var place = Places.FirstOrDefault(p => p.Code == code);
        if (place is null) Places.Add(new LotPlace(Id, code, zone, qty));
        else place.Change(qty);
        if (countsAsIn) QtyIn += qty;
    }

    public void Take(string code, decimal qty)
    {
        var place = Places.FirstOrDefault(p => p.Code == code)
            ?? throw new BusinessRuleException("stock.ubicacion", $"El grupo {Number} no tiene unidades en {code}.");
        Rule.Ensure(place.Qty >= qty, "stock.insuficiente", $"El grupo {Number} solo tiene {place.Qty:0.###} en {code}.");
        place.Change(-qty);
    }

    public int NextUnitNumber() => ++UnitsCreated;
}

/// <summary>Cantidad de un grupo en una ubicación. Nunca negativa (CHECK en la base).</summary>
public sealed class LotPlace
{
    private LotPlace() { Code = ""; }
    public LotPlace(Guid lotId, string code, ZoneCode zone, decimal qty) { LotId = lotId; Code = code; Zone = zone; Qty = qty; }
    public Guid LotId { get; private set; }
    public string Code { get; private set; }
    public ZoneCode Zone { get; private set; }
    public decimal Qty { get; private set; }
    public void Change(decimal delta) => Qty += delta;
}

public enum UnitStatus { EnBodega, Vendida, Taller, Baja, Proveedor }
public enum PackState { Cerrada, Abierta, SinCaja }

/// <summary>Pieza física con su propio código (L-0076-07): ubicación, estado, serie e historia.</summary>
public sealed class StockUnit : Entity
{
    private StockUnit() { Code = ""; }

    public StockUnit(Lot lot, int n, string location)
    {
        LotId = lot.Id;
        ProductId = lot.ProductId;
        N = n;
        Code = $"{lot.Number}-{n:00}";
        Location = location;
        Zone = Locations.ZoneOf(location);
        Status = UnitStatus.EnBodega;
        Pack = PackState.Cerrada;
    }

    public Guid LotId { get; private set; }
    public Guid ProductId { get; private set; }
    public int N { get; private set; }
    public string Code { get; private set; }
    public string? Location { get; private set; }
    public ZoneCode? Zone { get; private set; }
    public UnitStatus Status { get; private set; }
    public PackState Pack { get; private set; }
    public string? Serial { get; private set; }
    public string? Note { get; set; }
    public DateTimeOffset? ClaimAt { get; private set; }
    public string? ClaimReason { get; private set; }
    /// <summary>Documento con el que salió (V-10484, ST-0731).</summary>
    public string? OutRef { get; private set; }

    public bool InStock => Status == UnitStatus.EnBodega;

    public void MoveTo(string code)
    {
        Location = code;
        Zone = Locations.ZoneOf(code);
    }

    public void Out(UnitStatus status, string? reference)
    {
        Status = status;
        OutRef = reference;
        Location = null;
        Zone = null;
    }

    public void BackIn(string code)
    {
        Status = UnitStatus.EnBodega;
        OutRef = null;
        MoveTo(code);
    }

    public void SetSerial(string? serial) => Serial = string.IsNullOrWhiteSpace(serial) ? null : serial.Trim();
    public void SetPack(PackState pack) => Pack = pack;
    public void Claim(string reason, DateTimeOffset now) { ClaimAt = now; ClaimReason = reason; }
}

/// <summary>Historia de una unidad.</summary>
public sealed class UnitEvent
{
    private UnitEvent() { Type = ByName = ""; }

    public UnitEvent(Guid unitId, string type, Actor by, DateTimeOffset at, string? reference = null, string? from = null, string? to = null, string? note = null)
    {
        UnitId = unitId; Type = type; ById = by.Id; ByName = by.Name; At = at; Ref = reference; From = from; To = to; Note = note;
    }

    public long Id { get; private set; }
    public Guid UnitId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string Type { get; private set; }
    public string? Ref { get; private set; }
    public string? From { get; private set; }
    public string? To { get; private set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public string? Note { get; private set; }
}

public enum ReservationKind { Venta, Taller }

/// <summary>Reserva: baja lo disponible, no lo físico. Se libera al entregar, rechazar o vencer.</summary>
public sealed class Reservation : Entity
{
    private Reservation() { SourceRef = ""; }

    public Reservation(Guid productId, decimal qty, ReservationKind kind, Guid sourceId, string sourceRef, DateTimeOffset now, DateTimeOffset? expiresAt)
    {
        ProductId = productId; Qty = qty; Kind = kind; SourceId = sourceId; SourceRef = sourceRef; CreatedAt = now; ExpiresAt = expiresAt;
    }

    public Guid ProductId { get; private set; }
    public decimal Qty { get; private set; }
    public ReservationKind Kind { get; private set; }
    public Guid SourceId { get; private set; }
    public string SourceRef { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? ReleasedAt { get; private set; }
    public string? ReleaseReason { get; private set; }

    public bool IsActive => ReleasedAt is null;
    public void Release(DateTimeOffset now, string? reason) { ReleasedAt = now; ReleaseReason = reason; }
}

public enum MovementType
{
    Entrada, Salida, Reserva, LiberaReserva, Traslado, ACuarentena, Ajuste, EntregaTaller,
    Devolucion, CambioAlCliente, RegresaAlCliente, EnvioProveedor, Reubicacion,
}

/// <summary>Libro de movimientos. Solo se inserta: es la historia del inventario.</summary>
public sealed class StockMovement
{
    private StockMovement() { ByName = ""; }

    public StockMovement(MovementType type, Guid productId, decimal qty, ZoneCode? from, ZoneCode? to, string? reference, string? note, Actor by, DateTimeOffset at)
    {
        Type = type; ProductId = productId; Qty = qty; From = from; To = to; Ref = reference; Note = note;
        ById = by.Id; ByName = by.Name; At = at;
    }

    public long Id { get; private set; }
    public DateTimeOffset At { get; private set; }
    public MovementType Type { get; private set; }
    public Guid ProductId { get; private set; }
    /// <summary>Con signo en los ajustes; positiva en lo demás.</summary>
    public decimal Qty { get; private set; }
    public ZoneCode? From { get; private set; }
    public ZoneCode? To { get; private set; }
    public string? FromCode { get; set; }
    public string? ToCode { get; set; }
    public Guid? LotId { get; set; }
    public List<string> UnitCodes { get; set; } = [];
    public string? Ref { get; private set; }
    public string? Note { get; private set; }
    /// <summary>Marcado para revisar (ajuste sin documento o sin causa).</summary>
    public bool Flag { get; set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }

    public string Number => $"M-{Id}";
}

public enum CountStatus { EnCurso, Cerrado }

public enum CountCause { OtraUbicacion, Danada, Compra, Devolucion, ErrorRegistro, Robo, SinIdentificar, Baja, Venta }

/// <summary>Conteo por estante, ciego si se pide: quien cuenta no ve lo que dice el sistema.</summary>
public sealed class CycleCount : Entity, IAudited
{
    private CycleCount() { Number = Shelf = StartedByName = ""; }

    public CycleCount(string number, string shelf, bool blind, Actor by, DateTimeOffset now)
    {
        Number = number;
        Shelf = shelf;
        Zone = Locations.ZoneOf(shelf);
        Blind = blind;
        StartedById = by.Id;
        StartedByName = by.Name;
        StartedAt = now;
        Status = CountStatus.EnCurso;
    }

    public string Number { get; private set; }
    public string Shelf { get; private set; }
    public ZoneCode Zone { get; private set; }
    public bool Blind { get; private set; }
    public CountStatus Status { get; private set; }
    public Guid? StartedById { get; private set; }
    public string StartedByName { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public Stamp? Closed { get; private set; }
    public string? SummaryJson { get; private set; }
    public List<CycleCountLine> Lines { get; private set; } = [];

    public string AuditRef => Number;

    public void EnsureOpen() => Rule.Ensure(Status == CountStatus.EnCurso, "conteo.cerrado", $"El conteo {Number} ya se cerró.");

    public void Close(Actor by, DateTimeOffset now, string summaryJson)
    {
        EnsureOpen();
        Rule.Ensure(Lines.All(l => l.Final is not null), "conteo.incompleto", "Faltan piezas por contar.");
        Status = CountStatus.Cerrado;
        Closed = by.Now(now);
        SummaryJson = summaryJson;
    }
}

public sealed class CycleCountLine
{
    private CycleCountLine() { Code = ""; }

    public CycleCountLine(Guid countId, int index, Guid productId, string code, ZoneCode zone, decimal system, bool extra = false)
    {
        CountId = countId; Index = index; ProductId = productId; Code = code; Zone = zone; System = system; Extra = extra;
    }

    public long Id { get; private set; }
    public Guid CountId { get; private set; }
    public int Index { get; private set; }
    public Guid ProductId { get; private set; }
    public string Code { get; private set; }
    public ZoneCode Zone { get; private set; }
    /// <summary>Lo que dice el sistema. No se muestra a quien cuenta si el conteo es ciego.</summary>
    public decimal System { get; private set; }
    public decimal? Counted { get; set; }
    public decimal? Recount { get; set; }
    public bool Extra { get; private set; }
    public CountCause? Cause { get; set; }
    public string? CauseNote { get; set; }

    public decimal? Final => Recount ?? Counted;
    public decimal? Diff => Final is { } f ? f - System : null;
}

public enum AdjustmentStatus { Pendiente, Aprobado, Rechazado }

/// <summary>Ajuste de existencias. Solo se aplica al aprobarse.</summary>
public sealed class Adjustment : Entity, IAudited
{
    private Adjustment() { Number = Reason = RequestedByName = ""; }

    public Adjustment(string number, Guid productId, ZoneCode zone, string? code, decimal system, decimal counted, string reason, CountCause? cause, Actor by, DateTimeOffset now, Guid? countId = null, Guid? returnId = null, string? countRef = null)
    {
        Number = number; ProductId = productId; Zone = zone; Code = code; System = system; Counted = counted; Reason = reason; Cause = cause;
        RequestedById = by.Id; RequestedByName = by.Name; RequestedAt = now; CountId = countId; ReturnId = returnId; CountRef = countRef;
        Status = AdjustmentStatus.Pendiente;
    }

    public string Number { get; private set; }
    public Guid ProductId { get; private set; }
    public ZoneCode Zone { get; private set; }
    public string? Code { get; private set; }
    public decimal System { get; private set; }
    public decimal Counted { get; private set; }
    public string Reason { get; private set; }
    public CountCause? Cause { get; private set; }
    public AdjustmentStatus Status { get; private set; }
    public Guid? CountId { get; private set; }
    public string? CountRef { get; private set; }
    public Guid? ReturnId { get; private set; }
    public Guid? RequestedById { get; private set; }
    public string RequestedByName { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public Stamp? Decided { get; private set; }
    public string? DecisionNote { get; private set; }

    public decimal Diff => Counted - System;
    public string AuditRef => Number;

    public void Decide(bool approve, Actor by, DateTimeOffset now, string? note)
    {
        Rule.Ensure(Status == AdjustmentStatus.Pendiente, "ajuste.decidido", $"El ajuste {Number} ya se decidió.");
        Status = approve ? AdjustmentStatus.Aprobado : AdjustmentStatus.Rechazado;
        Decided = by.Now(now);
        DecisionNote = note;
    }
}
