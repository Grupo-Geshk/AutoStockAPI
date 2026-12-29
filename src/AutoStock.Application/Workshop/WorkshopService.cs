using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Settings;
using AutoStock.Domain.Workshop;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Workshop;

public sealed record PartRequestInput(string WorkOrder, string? Vehicle, Guid ProductId, decimal Qty, string? AutoclientRef, string? MechanicName);
public sealed record WorkshopDeliverInput(List<PickInput>? Picks);
public sealed record PartRequestDto(Guid Id, string Number, string WorkOrder, string? Vehicle, string Mechanic, Guid ProductId, string? ProductKey, string? ProductName, decimal Qty,
    decimal? UnitCost, decimal? OrderCostBefore, PartRequestStatus Status, string? Note, DateTimeOffset CreatedAt, string? DecidedBy, string? DecisionNote, string? AutoclientRef);

/// <summary>
/// Piezas para las órdenes de trabajo del Taller. Bodega aparta (no descuenta), entrega (descuenta una
/// sola vez, primero de la zona B), el mecánico marca instalada o la devuelve (entra a Cuarentena).
/// Cada paso se avisa a AutoClient por la bandeja de salida.
/// </summary>
public sealed class WorkshopService(IAppDbContext db, StockEngine stock, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    public async Task<List<PartRequestDto>> ListAsync(string? workOrder, CancellationToken ct)
    {
        Guard.Require(me, Permission.PedirPieza);
        var q = db.PartRequests.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(workOrder)) q = q.Where(r => r.WorkOrder == workOrder.Trim().ToUpper());
        // El mecánico ve sus solicitudes; Bodega y Administración, todas
        if (me.Role == Role.Mecanico) q = q.Where(r => r.MechanicId == me.UserId);
        var rows = await q.OrderByDescending(r => r.CreatedAt).Take(200)
            .Join(db.Products, r => r.ProductId, p => p.Id, (r, p) => new { r, p.Key, p.Name }).ToListAsync(ct);
        return [.. rows.Select(x => ToDto(x.r, x.Key, x.Name))];
    }

    /// <summary>Nueva solicitud. Aprobación si la pieza es especial o la OT acumula el umbral (no se evita dividiendo).</summary>
    public Task<PartRequestDto> CreateAsync(PartRequestInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.PedirPieza);
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.WorkOrder), "taller.ot", "Indica la orden de trabajo.");
        var rules = await db.RulesAsync(ct);
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == input.ProductId, ct) ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        p.EnsureQty(input.Qty);
        var ot = input.WorkOrder.Trim().ToUpperInvariant();
        // Bloqueo por OT: dos pedidos simultáneos de la misma orden no pueden esquivar el umbral
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({"ot:" + ot}))", ct);
        var before = await db.PartRequests.Where(r => r.WorkOrder == ot && r.Status != PartRequestStatus.Devuelta && r.Status != PartRequestStatus.Rechazada)
            .SumAsync(r => r.Qty * r.UnitCost, ct);
        var mechanic = me.Actor.Type == ActorType.AutoClient && input.MechanicName is { } n ? new Actor(null, n, ActorType.AutoClient) : me.Actor;
        var r = new PartRequest(await seq.NextAsync(Seq.Taller, ct), ot, input.Vehicle, mechanic, p.Id, input.Qty, p.Cost, before, p.IsSpecial, rules.WorkshopThreshold, clock.Now, input.AutoclientRef);
        db.PartRequests.Add(r);
        if (r.Status == PartRequestStatus.PendienteAprobacion)
            db.RequestApproval(ApprovalKind.Taller, r.Id, r.Number, $"{r.Number} · {r.WorkOrder}: {p.Key} × {r.Qty:0.###}", r.Cost + before, mechanic, clock.Now,
                p.IsSpecial ? ["especial"] : ["umbral"]);
        await db.SaveChangesAsync(ct);
        return ToDto(r, p.Key, p.Name);
    }, ct);

    /// <summary>Bodega valida y aparta la pieza: no descuenta el físico.</summary>
    public Task<PartRequestDto> ReserveAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var r = await LoadAsync(id, ct);
        var s = await stock.LoadAsync(r.ProductId, ct);
        r.MarkReserved(me.Actor, clock.Now);
        stock.Reserve(s, r.Qty, ReservationKind.Taller, r.Id, $"{r.Number} · {r.WorkOrder}", me.Actor, null);
        await db.SaveChangesAsync(ct);
        return ToDto(r, s.Product.Key, s.Product.Name);
    }, ct);

    /// <summary>Entrega al Taller: primero de su zona (B) y dentro de ella lo más antiguo.</summary>
    public Task<PartRequestDto> DeliverAsync(Guid id, WorkshopDeliverInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var r = await LoadAsync(id, ct);
        var s = await stock.LoadAsync(r.ProductId, ct);
        stock.Release(s, r.Id, null, me.Actor);
        Rule.Ensure(s.AvailableWorkshop >= r.Qty, "stock.insuficiente", "No hay suficiente disponible para el Taller.");
        r.MarkDelivered(me.Actor, clock.Now);
        var picks = stock.Resolve(s, r.Qty, input.Picks, ZoneCode.B, ZoneCode.A);
        stock.TakeOut(s, picks, MovementType.EntregaTaller, UnitStatus.Taller, me.Actor, $"{r.Number} · {r.WorkOrder}", null);
        r.PicksJson = Json.Write(picks);
        db.Enqueue("taller.pieza_entregada", Event(r, s.Product.Key), clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(r, s.Product.Key, s.Product.Name);
    }, ct);

    /// <summary>Instalar no vuelve a tocar el inventario.</summary>
    public Task<PartRequestDto> InstallAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.PedirPieza);
        var r = await LoadAsync(id, ct);
        r.MarkInstalled(me.Actor, clock.Now);
        var p = await db.Products.AsNoTracking().FirstAsync(x => x.Id == r.ProductId, ct);
        db.Enqueue("taller.pieza_instalada", Event(r, p.Key), clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(r, p.Key, p.Name);
    }, ct);

    /// <summary>Devuelta sin usar: vuelve a su grupo de origen, en Cuarentena hasta inspección.</summary>
    public Task<PartRequestDto> ReturnAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.PedirPieza);
        var r = await LoadAsync(id, ct);
        var s = await stock.LoadAsync(r.ProductId, ct);
        r.MarkReturned(me.Actor, clock.Now);
        var picks = Json.Read<List<Pick>>(r.PicksJson) ?? [];
        await stock.PutBackAsync(s, r.Qty, await stock.PlaceAsync(null, null, ZoneCode.C, ct), LotOrigin.Devolucion, me.Actor, $"{r.Number} · {r.WorkOrder}", "Devuelta sin usar por el Taller",
            MovementType.Devolucion, ct, [.. picks.SelectMany(p => p.Units)], picks.FirstOrDefault()?.LotId);
        db.Enqueue("taller.pieza_devuelta", Event(r, s.Product.Key), clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(r, s.Product.Key, s.Product.Name);
    }, ct);

    private async Task<PartRequest> LoadAsync(Guid id, CancellationToken ct) =>
        await db.PartRequests.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw Rule.NotFound("taller", "No existe esa solicitud.");

    private static object Event(PartRequest r, string key) => new
    {
        requestId = r.Id, number = r.Number, workOrder = r.WorkOrder, autoclientRef = r.AutoclientRef, productKey = key,
        qty = r.Qty, unitCost = r.UnitCost, status = r.Status.ToString(),
    };

    private PartRequestDto ToDto(PartRequest r, string? key, string? name)
    {
        var costs = me.Can(Permission.VerCostos);
        return new PartRequestDto(r.Id, r.Number, r.WorkOrder, r.Vehicle, r.MechanicName, r.ProductId, key, name, r.Qty, costs ? r.UnitCost : null, costs ? r.OrderCostBefore : null,
            r.Status, r.Note, r.CreatedAt, r.Decided?.ByName, r.DecisionNote, r.AutoclientRef);
    }
}
