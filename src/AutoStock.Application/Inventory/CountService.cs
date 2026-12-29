using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Inventory;

public sealed record CountLineDto(int Index, Guid ProductId, string? ProductKey, string? ProductName, string Code, ZoneCode Zone, decimal? System,
    decimal? Counted, decimal? Recount, bool Extra, decimal? Diff, CountCause? Cause);
public sealed record CountDto(Guid Id, string Number, string Shelf, ZoneCode Zone, bool Blind, CountStatus Status, string StartedBy, DateTimeOffset StartedAt,
    string? ClosedBy, DateTimeOffset? ClosedAt, CountSummary? Summary, List<CountLineDto> Lines);
public sealed record CountSummary(int Pieces, int Matched, int Diffs, List<string> Results);

public sealed record StartCountInput(string Shelf, bool Blind);
public sealed record CountLineInput(decimal? Counted, decimal? Recount);
public sealed record AddCountLineInput(Guid ProductId, decimal? Counted);
public sealed record CountResolution(int Index, CountCause Cause, string? Note, Guid? PurchaseOrderId);
public sealed record CloseCountInput(List<CountResolution> Resolutions);

/// <summary>Conteos cíclicos por estante (ciegos si se pide). Al cerrar, cada diferencia se resuelve según su causa.</summary>
public sealed class CountService(IAppDbContext db, StockEngine stock, InventoryService inventory, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    public async Task<List<CountDto>> ListAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var counts = await db.Counts.AsNoTracking().Include(c => c.Lines).OrderByDescending(c => c.StartedAt).Take(50).ToListAsync(ct);
        var keys = await ProductNamesAsync(counts.SelectMany(c => c.Lines.Select(l => l.ProductId)), ct);
        return [.. counts.Select(c => ToDto(c, keys))];
    }

    public async Task<CountDto> GetAsync(Guid id, CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var c = await db.Counts.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("conteo", "No existe ese conteo.");
        return ToDto(c, await ProductNamesAsync(c.Lines.Select(l => l.ProductId), ct));
    }

    public Task<CountDto> StartAsync(StartCountInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var shelf = input.Shelf.Trim().ToUpperInvariant();
        Rule.Ensure(Locations.IsValid(shelf) && shelf.Count(ch => ch == '-') == 1, "conteo.estante", "Indica el estante (ejemplo: A-01).");
        Rule.Ensure(!await db.Counts.AnyAsync(c => c.Shelf == shelf && c.Status == CountStatus.EnCurso, ct), "conteo.abierto", $"Ya hay un conteo en curso del estante {shelf}.");
        var count = new CycleCount(await seq.NextAsync(Seq.Conteo, ct), shelf, input.Blind, me.Actor, clock.Now);
        var places = await db.LotPlaces.AsNoTracking()
            .Where(p => p.Qty > 0 && (p.Code == shelf || p.Code.StartsWith(shelf + "-")))
            .Join(db.Lots, p => p.LotId, l => l.Id, (p, l) => new { l.ProductId, p.Code, p.Zone, p.Qty })
            .ToListAsync(ct);
        var i = 0;
        foreach (var g in places.GroupBy(x => new { x.ProductId, x.Code, x.Zone }).OrderBy(g => g.Key.Code))
            count.Lines.Add(new CycleCountLine(count.Id, i++, g.Key.ProductId, g.Key.Code, g.Key.Zone, g.Sum(x => x.Qty)));
        db.Counts.Add(count);
        await db.SaveChangesAsync(ct);
        return ToDto(count, await ProductNamesAsync(count.Lines.Select(l => l.ProductId), ct));
    }, ct);

    public Task<CountDto> SetLineAsync(Guid id, int index, CountLineInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var c = await LoadAsync(id, ct);
        c.EnsureOpen();
        var line = c.Lines.FirstOrDefault(l => l.Index == index) ?? throw Rule.NotFound("conteo_linea", "No existe esa línea del conteo.");
        Rule.Ensure(input.Counted is null or >= 0 && input.Recount is null or >= 0, "conteo.cantidad", "La cantidad no puede ser negativa.");
        line.Counted = input.Counted;
        line.Recount = input.Recount;
        await db.SaveChangesAsync(ct);
        return ToDto(c, await ProductNamesAsync(c.Lines.Select(l => l.ProductId), ct));
    }, ct);

    /// <summary>Pieza que apareció en el estante y no estaba en la lista.</summary>
    public Task<CountDto> AddLineAsync(Guid id, AddCountLineInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var c = await LoadAsync(id, ct);
        c.EnsureOpen();
        Rule.Ensure(await db.Products.AnyAsync(p => p.Id == input.ProductId, ct), "pieza.no_existe", "No existe esa pieza.");
        var line = new CycleCountLine(c.Id, c.Lines.Count == 0 ? 0 : c.Lines.Max(l => l.Index) + 1, input.ProductId, c.Shelf, c.Zone, 0, extra: true) { Counted = input.Counted };
        c.Lines.Add(line);
        db.CountLines.Add(line);
        await db.SaveChangesAsync(ct);
        return ToDto(c, await ProductNamesAsync(c.Lines.Select(l => l.ProductId), ct));
    }, ct);

    public Task CancelAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var c = await LoadAsync(id, ct);
        c.EnsureOpen();
        db.CountLines.RemoveRange(c.Lines);
        db.Counts.Remove(c);
        db.Log(me, clock.Now, "Bodega", "cancelar", nameof(CycleCount), c.Id.ToString(), c.Number, $"Canceló el conteo {c.Number} del estante {c.Shelf}.");
        await db.SaveChangesAsync(ct);
    }, ct);

    /// <summary>
    /// Cierra el conteo. Cada diferencia: otra ubicación (solo se registra), dañada (a Cuarentena),
    /// compra sin recibir (se recibe contra la orden) o ajuste por aprobar (todo lo demás).
    /// </summary>
    public Task<CountDto> CloseAsync(Guid id, CloseCountInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var c = await LoadAsync(id, ct);
        c.EnsureOpen();
        Rule.Ensure(c.Lines.All(l => l.Final is not null), "conteo.incompleto", "Faltan piezas por contar.");
        var byIndex = input.Resolutions.ToDictionary(r => r.Index);
        int reubicacion = 0, cuarentena = 0, recepcion = 0, ajuste = 0, sinIdentificar = 0, matched = 0;
        var now = clock.Now;

        await stock.LockAsync(c.Lines.Select(l => l.ProductId), ct);
        foreach (var l in c.Lines.OrderBy(l => l.Index))
        {
            var d = l.Diff!.Value;
            if (d == 0) { matched++; continue; }
            var r = byIndex.GetValueOrDefault(l.Index);
            var cause = r?.Cause ?? CountCause.SinIdentificar;
            l.Cause = cause;
            l.CauseNote = r?.Note;
            var note = $"{CauseLabel(cause)}{(string.IsNullOrWhiteSpace(r?.Note) ? "" : $": {r!.Note}")}";
            var s = await stock.LoadAsync(l.ProductId, ct, lockRow: false);

            if (cause == CountCause.OtraUbicacion)
            {
                stock.AddMovement(MovementType.Reubicacion, l.ProductId, d, l.Zone, l.Zone, c.Number, $"{(d < 0 ? "Faltaban" : "Sobraban")} en {l.Code}", me.Actor, now, l.Code, l.Code);
                reubicacion++;
            }
            else if (cause == CountCause.Danada && d < 0)
            {
                var qty = Math.Min(-d, s.Lots.SelectMany(x => x.Places).Where(p => p.Code == l.Code).Sum(p => p.Qty));
                if (qty > 0)
                {
                    var picks = s.Lots.SelectMany(x => x.Places.Where(p => p.Code == l.Code && p.Qty > 0).Select(p => (Lot: x, p.Qty)))
                        .Aggregate((Need: qty, List: new List<Pick>()), (acc, x) =>
                        {
                            if (acc.Need <= 0) return acc;
                            var take = Math.Min(acc.Need, x.Qty);
                            var units = s.Units.Where(u => u.LotId == x.Lot.Id && u.Location == l.Code).OrderBy(u => u.N).Take((int)take).Select(u => u.Code).ToList();
                            acc.List.Add(new Pick(x.Lot.Id, x.Lot.Number, l.Code, take, units));
                            return (acc.Need - take, acc.List);
                        }).List;
                    stock.Move(s, picks, await stock.PlaceAsync(null, null, ZoneCode.C, ct), me.Actor, c.Number, note);
                }
                cuarentena++;
            }
            else if (cause == CountCause.Compra && d > 0 && r?.PurchaseOrderId is { } poId)
            {
                var po = await db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == poId, ct) ?? throw Rule.NotFound("compra", "No existe esa orden de compra.");
                var line = po.Lines.FirstOrDefault(x => x.ProductId == l.ProductId) ?? throw Rule.Invalid("compra.pieza", "Esa pieza no está en la orden.");
                po.Receive(l.ProductId, d);
                await stock.ReceiveAsync(s, d, l.Code, LotOrigin.Compra, line.Price, me.Actor, po.Number, $"Encontrada en el conteo {c.Number}", ct, purchaseOrderId: po.Id, supplierId: po.SupplierId);
                s.Product.Cost = line.Price;
                recepcion++;
            }
            else
            {
                var zone = cause == CountCause.Devolucion ? ZoneCode.C : l.Zone;
                var code = cause == CountCause.Devolucion ? null : l.Code;
                var system = code is null ? s.OnHand(zone) : s.Lots.SelectMany(x => x.Places).Where(p => p.Code == code).Sum(p => p.Qty);
                await inventory.NewAdjustmentAsync(s, zone, code, Math.Max(0, system + d), note, cause, c.Id, c.Number, null, ct);
                ajuste++;
                if (cause == CountCause.SinIdentificar) sinIdentificar++;
            }
        }

        var touched = c.Lines.Select(l => l.ProductId).Distinct().ToList();
        await db.Products.Where(p => touched.Contains(p.Id)).ForEachAsync(p => p.LastCountAt = now, ct);

        var results = new List<string>();
        if (reubicacion > 0) results.Add($"{reubicacion} reubicación{(reubicacion > 1 ? "es" : "")}");
        if (cuarentena > 0) results.Add($"{cuarentena} a Cuarentena");
        if (recepcion > 0) results.Add($"{recepcion} recepción{(recepcion > 1 ? "es" : "")} de compra");
        if (ajuste > 0) results.Add($"{ajuste} ajuste{(ajuste > 1 ? "s" : "")} por aprobar{(sinIdentificar > 0 ? $" ({sinIdentificar} sin identificar)" : "")}");
        var summary = new CountSummary(c.Lines.Count, matched, c.Lines.Count - matched, results);
        c.Close(me.Actor, now, Json.Write(summary));

        // Los ajustes de un conteo van a Aprobaciones como un solo paquete
        if (ajuste > 0)
            db.RequestApproval(ApprovalKind.Conteo, c.Id, c.Number, $"Conteo {c.Number} · estante {c.Shelf}: {ajuste} ajuste{(ajuste > 1 ? "s" : "")}", null, me.Actor, now,
                sinIdentificar > 0 ? ["sin_identificar"] : null);

        await db.SaveChangesAsync(ct);
        return ToDto(c, await ProductNamesAsync(c.Lines.Select(l => l.ProductId), ct));
    }, ct);

    private async Task<CycleCount> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Counts.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw Rule.NotFound("conteo", "No existe ese conteo.");

    private async Task<Dictionary<Guid, (string Key, string Name)>> ProductNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Products.AsNoTracking().Where(p => list.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => (p.Key, p.Name), ct);
    }

    private CountDto ToDto(CycleCount c, Dictionary<Guid, (string Key, string Name)> names)
    {
        // En un conteo ciego en curso, quien cuenta no ve lo que dice el sistema (Administración sí)
        var hide = c.Blind && c.Status == CountStatus.EnCurso && !me.Can(Permission.Aprobar);
        return new CountDto(c.Id, c.Number, c.Shelf, c.Zone, c.Blind, c.Status, c.StartedByName, c.StartedAt, c.Closed?.ByName, c.Closed?.At,
            Json.Read<CountSummary>(c.SummaryJson),
            [.. c.Lines.OrderBy(l => l.Index).Select(l => new CountLineDto(l.Index, l.ProductId, names.GetValueOrDefault(l.ProductId).Key, names.GetValueOrDefault(l.ProductId).Name,
                l.Code, l.Zone, hide ? null : l.System, l.Counted, l.Recount, l.Extra, hide ? null : l.Diff, l.Cause))]);
    }

    public static string CauseLabel(CountCause c) => c switch
    {
        CountCause.OtraUbicacion => "Estaba en otra ubicación",
        CountCause.Danada => "Dañada",
        CountCause.Compra => "Compra sin recibir",
        CountCause.Devolucion => "Devolución sin registrar",
        CountCause.ErrorRegistro => "Error de registro",
        CountCause.Robo => "Posible pérdida o robo",
        CountCause.Baja => "Baja",
        CountCause.Venta => "Venta o entrega sin registrar",
        _ => "Sin identificar",
    };
}
