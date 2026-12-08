using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.History;

public sealed record HistoryItem(DateTimeOffset At, string Area, string Action, string By, string? Ref, string Detail);

/// <summary>Historial: la auditoría (todo cambio) más el libro de movimientos de bodega.</summary>
public sealed class HistoryService(IAppDbContext db, ICurrentUser me)
{
    public async Task<List<HistoryItem>> ListAsync(string? area, DateTimeOffset? from, DateTimeOffset? to, string? q, int take, CancellationToken ct)
    {
        Guard.Require(me, Permission.Aprobar);
        take = Math.Clamp(take, 1, 500);
        var items = new List<HistoryItem>();

        if (area is null or "Bodega")
        {
            var mq = db.Movements.AsNoTracking().AsQueryable();
            if (from is { } f) mq = mq.Where(m => m.At >= f);
            if (to is { } t) mq = mq.Where(m => m.At <= t);
            if (!string.IsNullOrWhiteSpace(q)) mq = mq.Where(m => (m.Ref != null && m.Ref.Contains(q)) || m.ByName.Contains(q));
            var moves = await mq.OrderByDescending(m => m.Id).Take(take)
                .Join(db.Products, m => m.ProductId, p => p.Id, (m, p) => new { m, p.Key }).ToListAsync(ct);
            items.AddRange(moves.Select(x => new HistoryItem(x.m.At, "Bodega", StockEngine.MovementLabel(x.m.Type), x.m.ByName, x.m.Ref,
                $"{StockEngine.MovementLabel(x.m.Type)} de {x.m.Qty:0.###} × {x.Key}{(x.m.Note is null ? "" : $" · {x.m.Note}")}")));
        }

        if (area is not "Bodega")
        {
            var aq = db.AuditEntries.AsNoTracking().Where(a => a.Action != "login");
            if (area is not null) aq = aq.Where(a => a.Area == area);
            if (from is { } f) aq = aq.Where(a => a.At >= f);
            if (to is { } t) aq = aq.Where(a => a.At <= t);
            if (!string.IsNullOrWhiteSpace(q)) aq = aq.Where(a => (a.EntityRef != null && a.EntityRef.Contains(q)) || a.ActorName.Contains(q));
            var audit = await aq.OrderByDescending(a => a.Id).Take(take).ToListAsync(ct);
            items.AddRange(audit.Select(a => new HistoryItem(a.At, a.Area, a.Action, a.ActorName, a.EntityRef, a.Detail ?? Describe(a.Action, a.EntityType, a.EntityRef))));
        }

        return [.. items.OrderByDescending(i => i.At).Take(take)];
    }

    private static string Describe(string action, string type, string? reference) => action switch
    {
        "alta" => $"Creó {type} {reference}",
        "cambio" => $"Cambió {type} {reference}",
        _ => $"{action} {type} {reference}",
    };
}

public sealed record DashboardDto(decimal TodaySales, int TodayCount, decimal MonthSales, decimal? MonthMargin, int OpenQuotes, int ToDeliver, int PendingApprovals,
    int LowStock, bool CashOpen, List<DailySales> Last30);
public sealed record DailySales(DateOnly Day, decimal Total, int Count);

/// <summary>Panel del negocio (Administración). Los números salen de las ventas reales.</summary>
public sealed class DashboardService(IAppDbContext db, Catalog.CatalogService catalog, ICurrentUser me, IClock clock)
{
    private static readonly TimeZoneInfo Panama = TimeZoneInfo.FindSystemTimeZoneById("America/Panama");

    public async Task<DashboardDto> GetAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.VerCostos);
        var localNow = TimeZoneInfo.ConvertTime(clock.Now, Panama);
        // PostgreSQL (timestamptz) solo acepta UTC: el inicio del día de Panamá se pasa a UTC
        var todayStart = new DateTimeOffset(localNow.Date, localNow.Offset).ToUniversalTime();
        var monthStart = new DateTimeOffset(new DateTime(localNow.Year, localNow.Month, 1), localNow.Offset).ToUniversalTime();
        var since = todayStart.AddDays(-29);

        var sold = await db.Sales.AsNoTracking().Include(s => s.Lines)
            .Where(s => s.Status == SaleStatus.Facturada && s.Delivered!.At >= (since < monthStart ? since : monthStart)).ToListAsync(ct);
        var today = sold.Where(s => s.Delivered!.At >= todayStart).ToList();
        var month = sold.Where(s => s.Delivered!.At >= monthStart).ToList();
        var last30 = sold.Where(s => s.Delivered!.At >= since)
            .GroupBy(s => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(s.Delivered!.At, Panama).Date))
            .Select(g => new DailySales(g.Key, Money.R2(g.Sum(s => s.Subtotal)), g.Count())).OrderBy(d => d.Day).ToList();

        var ids = await db.Products.AsNoTracking().Where(p => p.MinQty > 0 && p.Status == Domain.Catalog.ProductStatus.Activo).Select(p => p.Id).ToListAsync(ct);
        var stock = await catalog.AvailabilityAsync(ids, ct);

        return new DashboardDto(
            Money.R2(today.Sum(s => s.Subtotal)), today.Count, Money.R2(month.Sum(s => s.Subtotal)),
            Money.R2(month.Sum(s => s.Subtotal - s.Lines.Sum(l => l.Cost * l.Qty))),
            await db.Sales.CountAsync(s => s.Status == SaleStatus.Borrador || s.Status == SaleStatus.Enviada || s.Status == SaleStatus.PrecioPorAutorizar, ct),
            await db.Sales.CountAsync(s => s.Status == SaleStatus.Aprobada, ct),
            await db.Approvals.CountAsync(a => a.Status == ApprovalStatus.Pendiente, ct),
            stock.Values.Count(v => v.Low),
            await db.CashSessions.AnyAsync(s => s.Status == Domain.Cash.CashSessionStatus.Abierta, ct),
            last30);
    }
}
