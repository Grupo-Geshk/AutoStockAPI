using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Inventory;

// ---- DTOs ----------------------------------------------------------------------------------

public sealed record PlaceDto(string Code, ZoneCode Zone, decimal Qty);
public sealed record LotDto(Guid Id, string Number, LotOrigin Origin, DateTimeOffset ReceivedAt, string ReceivedBy, decimal? UnitCost, decimal QtyIn,
    string? SourceRef, string? DeliveredBy, string? SupplierInvoice, int? PackSize, List<PlaceDto> Places, Guid? PurchaseOrderId = null, Guid? SupplierId = null);
public sealed record UnitDto(Guid Id, string Code, string Lot, string? Location, ZoneCode? Zone, UnitStatus Status, PackState Pack, string? Serial, string? ClaimReason, string? OutRef);
public sealed record ReservationDto(Guid Id, ReservationKind Kind, decimal Qty, string SourceRef, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt);
public sealed record StockDto(Guid ProductId, string Key, decimal A, decimal B, decimal C, decimal ReservedSales, decimal ReservedWorkshop,
    decimal AvailableCounter, decimal AvailableWorkshop, decimal Min, bool Low, List<LotDto> Lots, List<UnitDto> Units, List<ReservationDto> Reservations);
public sealed record MovementDto(long Id, string Number, DateTimeOffset At, string Type, Guid ProductId, string? ProductKey, decimal Qty, ZoneCode? From, ZoneCode? To,
    string? FromCode, string? ToCode, string? Ref, string? Note, List<string> Units, bool Flag, string By);
public sealed record UnitEventDto(DateTimeOffset At, string Type, string? Ref, string? From, string? To, string By, string? Note);

public sealed record TransferInput(Guid ProductId, decimal Qty, ZoneCode From, string To, string? Note, List<PickInput>? Picks);
public sealed record UnitQuarantineInput(string Reason);
public sealed record UnitReleaseInput(string? To, string? Note);
public sealed record UnitClaimInput(string Reason);
public sealed record UnitSerialInput(string? Serial);
public sealed record UnitPackInput(PackState Pack);
public sealed record InitialStockInput(Guid ProductId, decimal Qty, string Location, decimal? UnitCost, string? Note);
public sealed record AdjustmentInput(Guid ProductId, ZoneCode Zone, string? Code, decimal Counted, string Reason, CountCause? Cause);

public sealed record AdjustmentDto(Guid Id, string Number, Guid ProductId, string? ProductKey, ZoneCode Zone, string? Code, decimal System, decimal Counted, decimal Diff,
    string Reason, CountCause? Cause, AdjustmentStatus Status, string? CountRef, string RequestedBy, DateTimeOffset RequestedAt, string? DecidedBy, string? DecisionNote);

public sealed class InventoryService(IAppDbContext db, StockEngine stock, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    // ---- Consultas ------------------------------------------------------------------------

    public async Task<StockDto> GetStockAsync(Guid productId, CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        var s = await stock.LoadAsync(productId, ct, lockRow: false);
        return ToStockDto(s, me.Can(Permission.VerCostos));
    }

    /// <summary>Existencias de todas las piezas de una vez (la app las carga al abrir).</summary>
    public async Task<List<StockDto>> AllStockAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        var costs = me.Can(Permission.VerCostos);
        var products = await db.Products.AsNoTracking().OrderBy(p => p.Key).ToListAsync(ct);
        var lots = (await db.Lots.AsNoTracking().Include(l => l.Places).Where(l => l.Places.Any(p => p.Qty > 0))
            .OrderBy(l => l.ReceivedAt).ThenBy(l => l.Number).ToListAsync(ct)).ToLookup(l => l.ProductId);
        var units = (await db.Units.AsNoTracking().Where(u => u.Status == UnitStatus.EnBodega).OrderBy(u => u.N).ToListAsync(ct)).ToLookup(u => u.ProductId);
        var res = (await db.Reservations.AsNoTracking().Where(r => r.ReleasedAt == null).ToListAsync(ct)).ToLookup(r => r.ProductId);
        return [.. products.Select(p => ToStockDto(new StockState { Product = p, Lots = [.. lots[p.Id]], Units = [.. units[p.Id]], Reservations = [.. res[p.Id]] }, costs))];
    }

    private static StockDto ToStockDto(StockState s, bool costs)
    {
        var lotNumbers = s.Lots.ToDictionary(l => l.Id, l => l.Number);
        return new StockDto(s.Product.Id, s.Product.Key, s.OnHand(ZoneCode.A), s.OnHand(ZoneCode.B), s.OnHand(ZoneCode.C),
            s.Reserved(ReservationKind.Venta), s.Reserved(ReservationKind.Taller), s.AvailableCounter, s.AvailableWorkshop, s.Product.MinQty,
            s.AvailableWorkshop < s.Product.MinQty,
            [.. s.Lots.Select(l => ToDto(l, costs))],
            [.. s.Units.Select(u => new UnitDto(u.Id, u.Code, lotNumbers.GetValueOrDefault(u.LotId, ""), u.Location, u.Zone, u.Status, u.Pack, u.Serial, u.ClaimReason, u.OutRef))],
            [.. s.Reservations.Select(r => new ReservationDto(r.Id, r.Kind, r.Qty, r.SourceRef, r.CreatedAt, r.ExpiresAt))]);
    }

    public static LotDto ToDto(Lot l, bool costs) => new(l.Id, l.Number, l.Origin, l.ReceivedAt, l.ReceivedByName, costs ? l.UnitCost : null, l.QtyIn,
        l.SourceRef, l.DeliveredBy, l.SupplierInvoice, l.PackSize, [.. l.Places.Where(p => p.Qty > 0).Select(p => new PlaceDto(p.Code, p.Zone, p.Qty))], l.PurchaseOrderId, l.SupplierId);

    public async Task<Page<MovementDto>> MovementsAsync(Guid? productId, string? reference, int skip, int take, CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var q = db.Movements.AsNoTracking().AsQueryable();
        if (productId is { } pid) q = q.Where(m => m.ProductId == pid);
        if (!string.IsNullOrWhiteSpace(reference)) q = q.Where(m => m.Ref != null && m.Ref.Contains(reference));
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(m => m.Id).Skip(skip).Take(Math.Clamp(take, 1, 200))
            .Join(db.Products, m => m.ProductId, p => p.Id, (m, p) => new { m, p.Key })
            .ToListAsync(ct);
        return new Page<MovementDto>([.. rows.Select(r => ToDto(r.m, r.Key))], total, skip, take);
    }

    public static MovementDto ToDto(StockMovement m, string? key) => new(m.Id, m.Number, m.At, StockEngine.MovementLabel(m.Type), m.ProductId, key, m.Qty, m.From, m.To,
        m.FromCode, m.ToCode, m.Ref, m.Note, m.UnitCodes, m.Flag, m.ByName);

    public async Task<List<UnitEventDto>> UnitHistoryAsync(string unitCode, CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var unit = await db.Units.AsNoTracking().FirstOrDefaultAsync(u => u.Code == unitCode, ct) ?? throw Rule.NotFound("unidad", $"No existe la unidad {unitCode}.");
        return await db.UnitEvents.AsNoTracking().Where(e => e.UnitId == unit.Id).OrderBy(e => e.Id)
            .Select(e => new UnitEventDto(e.At, e.Type, e.Ref, e.From, e.To, e.ByName, e.Note)).ToListAsync(ct);
    }

    // ---- Traslados y unidades ---------------------------------------------------------------

    public Task<StockDto> TransferAsync(TransferInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var s = await stock.LoadAsync(input.ProductId, ct);
        s.Product.EnsureQty(input.Qty);
        var picks = stock.Resolve(s, input.Qty, input.Picks, input.From);
        // Lo que se saca de A no puede dejar sin cubrir lo ya reservado para ventas
        if (input.From == ZoneCode.A && Locations.ZoneOf(input.To) != ZoneCode.A)
            Rule.Ensure(s.AvailableCounter >= input.Qty, "stock.reservado", "Parte de esas unidades están reservadas para una venta.");
        stock.Move(s, picks, input.To.ToUpperInvariant(), me.Actor, null, input.Note);
        await db.SaveChangesAsync(ct);
        return await GetStockAsync(input.ProductId, ct);
    }, ct);

    private async Task<(StockUnit Unit, StockState State)> LoadUnitAsync(string unitCode, CancellationToken ct)
    {
        var u0 = await db.Units.AsNoTracking().FirstOrDefaultAsync(u => u.Code == unitCode, ct) ?? throw Rule.NotFound("unidad", $"No existe la unidad {unitCode}.");
        var s = await stock.LoadAsync(u0.ProductId, ct);
        var unit = s.Units.FirstOrDefault(u => u.Code == unitCode) ?? await db.Units.FirstAsync(u => u.Code == unitCode, ct);
        return (unit, s);
    }

    /// <summary>Esa unidad (y solo esa) pasa a Cuarentena: no cambia el total, sí lo vendible.</summary>
    public Task UnitQuarantineAsync(string unitCode, UnitQuarantineInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var (u, s) = await LoadUnitAsync(unitCode, ct);
        Rule.Ensure(u.InStock && u.Zone != ZoneCode.C, "unidad.no_movible", "La unidad no está en una zona de venta.");
        var lot = s.Lots.First(l => l.Id == u.LotId);
        stock.Move(s, [new Pick(lot.Id, lot.Number, u.Location!, 1, [u.Code])], Locations.DefaultFor(null, ZoneCode.C), me.Actor, u.Code, input.Reason);
        await db.SaveChangesAsync(ct);
    }, ct);

    /// <summary>Inspeccionada y apta: vuelve a la zona Principal.</summary>
    public Task UnitReleaseAsync(string unitCode, UnitReleaseInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var (u, s) = await LoadUnitAsync(unitCode, ct);
        Rule.Ensure(u.InStock && u.Zone == ZoneCode.C, "unidad.no_en_cuarentena", "La unidad no está en Cuarentena.");
        var to = input.To?.Trim().ToUpperInvariant() is { } t && Locations.IsValid(t) && Locations.ZoneOf(t) == ZoneCode.A ? t : Locations.DefaultFor(s.Product.Location, ZoneCode.A);
        var lot = s.Lots.First(l => l.Id == u.LotId);
        stock.Move(s, [new Pick(lot.Id, lot.Number, u.Location!, 1, [u.Code])], to, me.Actor, u.Code, input.Note ?? "Inspeccionada: apta para la venta");
        await db.SaveChangesAsync(ct);
    }, ct);

    /// <summary>Marca la unidad y abre la garantía con el proveedor (si no hay una abierta).</summary>
    public Task UnitClaimAsync(string unitCode, UnitClaimInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var (u, _) = await LoadUnitAsync(unitCode, ct);
        var now = clock.Now;
        var open = await db.SupplierClaims.AnyAsync(c => c.UnitCodes.Contains(u.Code) && (c.Status == ClaimStatus.PorEnviar || c.Status == ClaimStatus.Enviada), ct);
        if (!open)
        {
            var supplierId = await db.Lots.Where(l => l.Id == u.LotId).Select(l => l.SupplierId).FirstAsync(ct);
            db.SupplierClaims.Add(new SupplierClaim(await seq.NextAsync(Seq.Garantia, ct), u.ProductId, 1, [u.Code], supplierId, input.Reason, null, me.Actor, now));
        }
        u.Claim(input.Reason, now);
        db.UnitEvents.Add(new UnitEvent(u.Id, "Reclamo al proveedor", me.Actor, now, note: input.Reason));
        await db.SaveChangesAsync(ct);
    }, ct);

    public Task UnitSerialAsync(string unitCode, UnitSerialInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var u = await db.Units.FirstOrDefaultAsync(x => x.Code == unitCode, ct) ?? throw Rule.NotFound("unidad", $"No existe la unidad {unitCode}.");
        u.SetSerial(input.Serial);
        db.UnitEvents.Add(new UnitEvent(u.Id, u.Serial is null ? "Serie borrada" : "Serie registrada", me.Actor, clock.Now, note: u.Serial));
        await db.SaveChangesAsync(ct);
    }, ct);

    public Task UnitPackAsync(string unitCode, UnitPackInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var u = await db.Units.FirstOrDefaultAsync(x => x.Code == unitCode, ct) ?? throw Rule.NotFound("unidad", $"No existe la unidad {unitCode}.");
        u.SetPack(input.Pack);
        var label = input.Pack switch { PackState.Cerrada => "Caja cerrada", PackState.Abierta => "Caja abierta", _ => "Sin caja" };
        db.UnitEvents.Add(new UnitEvent(u.Id, label, me.Actor, clock.Now));
        await db.SaveChangesAsync(ct);
    }, ct);

    /// <summary>Inventario inicial (carga del inventario actual del negocio). Solo Administración.</summary>
    public Task<StockDto> InitialStockAsync(InitialStockInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        var s = await stock.LoadAsync(input.ProductId, ct);
        await stock.ReceiveAsync(s, input.Qty, input.Location.ToUpperInvariant(), LotOrigin.Inicial, input.UnitCost ?? s.Product.Cost, me.Actor, "Inventario inicial", input.Note, ct);
        await db.SaveChangesAsync(ct);
        return await GetStockAsync(input.ProductId, ct);
    }, ct);

    // ---- Ajustes ------------------------------------------------------------------------------

    /// <summary>Pide un ajuste. No toca el stock hasta que lo apruebe un Administrador.</summary>
    public Task<AdjustmentDto> RequestAdjustmentAsync(AdjustmentInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        Rule.Ensure(input.Counted >= 0, "ajuste.cantidad", "La cantidad contada no puede ser negativa.");
        Rule.Ensure(input.Reason.Trim().Length >= 5, "ajuste.motivo", "Explica el motivo del ajuste.");
        var s = await stock.LoadAsync(input.ProductId, ct);
        var adj = await NewAdjustmentAsync(s, input.Zone, input.Code, input.Counted, input.Reason, input.Cause, null, null, null, ct);
        db.RequestApproval(ApprovalKind.Ajuste, adj.Id, adj.Number, $"Ajuste {s.Product.Key} ({adj.Diff:+0.###;-0.###})", null, me.Actor, clock.Now,
            input.Cause == CountCause.SinIdentificar ? ["sin_identificar"] : null);
        await db.SaveChangesAsync(ct);
        return ToDto(adj, s.Product.Key);
    }, ct);

    internal async Task<Adjustment> NewAdjustmentAsync(StockState s, ZoneCode zone, string? code, decimal counted, string reason, CountCause? cause,
        Guid? countId, string? countRef, Guid? returnId, CancellationToken ct)
    {
        var system = code is { } c && Locations.IsValid(c)
            ? s.Lots.SelectMany(l => l.Places).Where(p => p.Code == c).Sum(p => p.Qty)
            : s.OnHand(zone);
        var adj = new Adjustment(await seq.NextAsync(Seq.Ajuste, ct), s.Product.Id, zone, code, system, counted, reason, cause, me.Actor, clock.Now, countId, returnId, countRef);
        db.Adjustments.Add(adj);
        return adj;
    }

    /// <summary>Aplica (o rechaza) un ajuste. Lo llama Aprobaciones dentro de su transacción.</summary>
    internal async Task DecideAdjustmentAsync(Adjustment adj, bool approve, string? note, CancellationToken ct)
    {
        adj.Decide(approve, me.Actor, clock.Now, note);
        if (!approve || adj.Diff == 0) return;
        var s = await stock.LoadAsync(adj.ProductId, ct);
        var reference = adj.CountRef is { } cr ? $"{cr} · {adj.Number}" : adj.Number;
        var who = new Actor(me.Actor.Id, $"Solicitó {adj.RequestedByName} · aprobó {me.Actor.Name}", me.Actor.Type);
        var flag = adj.Cause == CountCause.SinIdentificar || adj.Reason.Contains("sin documento", StringComparison.OrdinalIgnoreCase);
        if (adj.Diff > 0)
        {
            var code = adj.Code is { } c && Locations.IsValid(c) ? c : Locations.DefaultFor(s.Product.Location, adj.Zone);
            await stock.ReceiveAsync(s, adj.Diff, code, LotOrigin.Ajuste, s.Product.Cost, who, reference, adj.Reason, ct, movement: MovementType.Ajuste, flag: flag);
        }
        else
        {
            var want = -adj.Diff;
            var places = s.Lots.SelectMany(l => l.Places.Where(p => p.Zone == adj.Zone && p.Qty > 0).Select(p => (Lot: l, Place: p)))
                .OrderByDescending(x => x.Place.Code == adj.Code).ToList();
            var picks = new List<Pick>();
            foreach (var (lot, place) in places)
            {
                if (want <= 0) break;
                var take = Math.Min(want, place.Qty);
                var units = s.Units.Where(u => u.LotId == lot.Id && u.Location == place.Code).OrderByDescending(u => u.N).Take((int)take).Select(u => u.Code).ToList();
                picks.Add(new Pick(lot.Id, lot.Number, place.Code, take, units));
                want -= take;
            }
            if (picks.Count == 0) return;
            stock.TakeOut(s, picks, MovementType.Ajuste, UnitStatus.Baja, who, reference, adj.Reason, negative: true, flag: flag);
        }
    }

    public async Task<List<AdjustmentDto>> AdjustmentsAsync(AdjustmentStatus? status, CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var q = db.Adjustments.AsNoTracking();
        if (status is { } st) q = q.Where(a => a.Status == st);
        var rows = await q.OrderByDescending(a => a.RequestedAt).Take(200)
            .Join(db.Products, a => a.ProductId, p => p.Id, (a, p) => new { a, p.Key }).ToListAsync(ct);
        return [.. rows.Select(r => ToDto(r.a, r.Key))];
    }

    public static AdjustmentDto ToDto(Adjustment a, string? key) => new(a.Id, a.Number, a.ProductId, key, a.Zone, a.Code, a.System, a.Counted, a.Diff, a.Reason, a.Cause,
        a.Status, a.CountRef, a.RequestedByName, a.RequestedAt, a.Decided?.ByName, a.DecisionNote);
}
