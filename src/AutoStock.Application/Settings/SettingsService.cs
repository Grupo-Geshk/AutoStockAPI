using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Settings;

public sealed record BusinessDto(string TradeName, string ShortName, string LegalName, string Activity, string Phone, string Whatsapp, string Email, string Address,
    string District, string Province, string Hours, bool SupportAccessEnabled);
public sealed record BillingDto(string Ruc, string Dv, TaxpayerType Taxpayer, bool ItbmsRegistered, decimal ItbmsRate, string? PacProvider, string Branch, string Point,
    string InvoiceSeries, string PaymentTerms, string Footer, string Currency);
public sealed record RulesDto(decimal PriceLimitPct, decimal PriceLimitAmount, decimal WorkshopThreshold, decimal SpecialOrderMinDepositPct, decimal CashOpening,
    decimal CashDiffLimit, decimal CashCap, int QuoteValidDays, int QuoteReserveDays);
public sealed record ZoneDto(string Code, string Name, string Hint, ZoneCode? Kind = null);
public sealed record ZoneInput(ZoneCode Kind, string Name, string? Hint);
public sealed record ShelfDto(string Code, string? Name, int Levels = 1);
public sealed record ShelfInput(string Zone, string? Name, int? Levels);
public sealed record ShelfPatch(string? Name, int? Levels);
/// <summary>Resultado de empezar de cero: cuántas bodegas y estanterías se quitaron y cuáles quedaron.</summary>
public sealed record ResetResult(int ZonesRemoved, int ShelvesRemoved, List<string> Kept, SettingsDto Settings);
public sealed record SettingsDto(BusinessDto Business, BillingDto Billing, RulesDto Rules, List<ZoneDto> Zones, List<ShelfDto> Shelves);

/// <summary>Configuración del negocio: datos, facturación, reglas, zonas y estantes. La edita un Administrador.</summary>
public sealed class SettingsService(IAppDbContext db, IUnitOfWork uow, ICurrentUser me)
{
    public async Task<SettingsDto> GetAsync(CancellationToken ct)
    {
        var b = await db.Business.AsNoTracking().SingleAsync(ct);
        var f = await db.Billing.AsNoTracking().SingleAsync(ct);
        var r = await db.Rules.AsNoTracking().SingleAsync(ct);
        var zones = (await db.Zones.AsNoTracking().ToListAsync(ct))
            .OrderBy(z => z.Kind).ThenBy(z => z.Code.Length).ThenBy(z => z.Code, StringComparer.Ordinal)
            .Select(z => new ZoneDto(z.Code, z.Name, z.Hint, z.Kind)).ToList();
        var shelves = (await db.Shelves.AsNoTracking().ToListAsync(ct))
            .OrderBy(s => s.Bodega.Length).ThenBy(s => s.Code, StringComparer.Ordinal)
            .Select(s => new ShelfDto(s.Code, s.Name, s.Levels)).ToList();
        return new SettingsDto(
            new BusinessDto(b.TradeName, b.ShortName, b.LegalName, b.Activity, b.Phone, b.Whatsapp, b.Email, b.Address, b.District, b.Province, b.Hours, b.SupportAccessEnabled),
            new BillingDto(f.Ruc, f.Dv, f.Taxpayer, f.ItbmsRegistered, f.ItbmsRate, f.PacProvider, f.Branch, f.Point, f.InvoiceSeries, f.PaymentTerms, f.Footer, f.Currency),
            new RulesDto(r.PriceLimitPct, r.PriceLimitAmount, r.WorkshopThreshold, r.SpecialOrderMinDepositPct, r.CashOpening, r.CashDiffLimit, r.CashCap, r.QuoteValidDays, r.QuoteReserveDays),
            zones, shelves);
    }

    public Task<SettingsDto> SetBusinessAsync(BusinessDto i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        Rule.Ensure(!string.IsNullOrWhiteSpace(i.TradeName), "negocio.nombre", "El negocio necesita nombre.");
        var b = await db.Business.SingleAsync(ct);
        (b.TradeName, b.ShortName, b.LegalName, b.Activity, b.Phone, b.Whatsapp, b.Email, b.Address, b.District, b.Province, b.Hours, b.SupportAccessEnabled) =
            (i.TradeName.Trim(), i.ShortName, i.LegalName, i.Activity, i.Phone, i.Whatsapp, i.Email, i.Address, i.District, i.Province, i.Hours, i.SupportAccessEnabled);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    public Task<SettingsDto> SetBillingAsync(BillingDto i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        Rule.Ensure(i.ItbmsRate is >= 0 and < 1, "facturacion.itbms", "El ITBMS va como fracción (0.07).");
        var f = await db.Billing.SingleAsync(ct);
        (f.Ruc, f.Dv, f.Taxpayer, f.ItbmsRegistered, f.ItbmsRate, f.PacProvider, f.Branch, f.Point, f.InvoiceSeries, f.PaymentTerms, f.Footer, f.Currency) =
            (i.Ruc.Trim(), i.Dv.Trim(), i.Taxpayer, i.ItbmsRegistered, i.ItbmsRate, i.PacProvider, i.Branch, i.Point, i.InvoiceSeries, i.PaymentTerms, i.Footer, i.Currency);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    public Task<SettingsDto> SetRulesAsync(RulesDto i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        Rule.Ensure(i.PriceLimitPct is >= 0 and <= 1 && i.SpecialOrderMinDepositPct is >= 0 and <= 1, "reglas.porcentaje", "Los porcentajes van como fracción (0.15).");
        Rule.Ensure(i.QuoteValidDays > 0 && i.QuoteReserveDays > 0, "reglas.dias", "Los días deben ser mayores que cero.");
        var r = await db.Rules.SingleAsync(ct);
        (r.PriceLimitPct, r.PriceLimitAmount, r.WorkshopThreshold, r.SpecialOrderMinDepositPct, r.CashOpening, r.CashDiffLimit, r.CashCap, r.QuoteValidDays, r.QuoteReserveDays) =
            (i.PriceLimitPct, i.PriceLimitAmount, i.WorkshopThreshold, i.SpecialOrderMinDepositPct, i.CashOpening, i.CashDiffLimit, i.CashCap, i.QuoteValidDays, i.QuoteReserveDays);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>Cambia el nombre y la ayuda de una bodega: las reglas de su tipo no cambian.</summary>
    public Task<SettingsDto> SetZoneAsync(string code, ZoneDto i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        code = code.Trim().ToUpperInvariant();
        Rule.Ensure(!string.IsNullOrWhiteSpace(i.Name), "bodega.nombre", "La bodega necesita un nombre.");
        var z = await db.Zones.FirstOrDefaultAsync(x => x.Code == code, ct) ?? throw Rule.NotFound("bodega", $"No existe la bodega {code}.");
        z.Name = Clip(i.Name, 60);
        z.Hint = Clip(i.Hint ?? "", 160);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>
    /// Bodega nueva del tipo indicado. Su código es la letra del tipo (A) o, si ya está, A2, A3… Nace con su
    /// estantería 01 y el estante 1, para que se pueda guardar mercancía en ella de inmediato.
    /// </summary>
    public Task<SettingsDto> AddZoneAsync(ZoneInput i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        Rule.Ensure(!string.IsNullOrWhiteSpace(i.Name), "bodega.nombre", "La bodega necesita un nombre.");
        var name = Clip(i.Name, 60);
        var all = await db.Zones.ToListAsync(ct);
        Rule.Ensure(!all.Any(z => string.Equals(z.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)), "bodega.repetida", $"Ya hay una bodega llamada {name}.");
        var letter = i.Kind.ToString();
        var used = all.Where(z => z.Kind == i.Kind).Select(z => z.Code).ToHashSet();
        var code = new[] { letter }.Concat(Enumerable.Range(2, 98).Select(k => $"{letter}{k}")).FirstOrDefault(c => !used.Contains(c));
        Rule.Ensure(code is not null, "bodega.limite", "Ya no caben más bodegas de ese tipo.");
        db.Zones.Add(new Zone(code!, i.Kind, name, Clip(i.Hint ?? "", 160)));
        // Por si quedó una estantería suelta de una bodega borrada con el mismo código
        if (!await db.Shelves.AnyAsync(s => s.Code == $"{code}-01", ct)) db.Shelves.Add(new Shelf($"{code}-01", null, 1));
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>Quita una bodega (cualquiera, también las de siempre) si no le queda mercancía ni conteos abiertos.</summary>
    public Task<SettingsDto> RemoveZoneAsync(string code, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        code = code.Trim().ToUpperInvariant();
        var z = await db.Zones.FirstOrDefaultAsync(x => x.Code == code, ct) ?? throw Rule.NotFound("bodega", $"No existe la bodega {code}.");
        var prefix = code + "-";
        await EnsureEmptyAsync(prefix, $"La bodega {z.Name}", ct);
        await db.Shelves.Where(s => s.Code.StartsWith(prefix)).ExecuteDeleteAsync(ct);
        db.Zones.Remove(z);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>Estantería nueva en una bodega: toma el siguiente número libre y nace con la subdivisión 1.</summary>
    public Task<SettingsDto> AddShelfAsync(ShelfInput i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        var zone = (i.Zone ?? "").Trim().ToUpperInvariant();
        Rule.Ensure(await db.Zones.AnyAsync(z => z.Code == zone, ct), "bodega.no_existe", "Elige una bodega que exista.");
        var prefix = zone + "-";
        var used = (await db.Shelves.Where(s => s.Code.StartsWith(prefix)).Select(s => s.Code).ToListAsync(ct)).ToHashSet();
        var n = Enumerable.Range(1, 99).FirstOrDefault(k => !used.Contains($"{prefix}{k:00}"));
        Rule.Ensure(n > 0, "estante.limite", "Esa bodega ya tiene 99 estanterías.");
        var name = string.IsNullOrWhiteSpace(i.Name) ? null : Clip(i.Name, 60);
        db.Shelves.Add(new Shelf($"{prefix}{n:00}", name, i.Levels ?? 1));
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>
    /// Nombre y subdivisiones de una estantería (si no existe, se crea). Sin nombre se queda con su código.
    /// Las subdivisiones no bajan si en las que se quitan queda mercancía.
    /// </summary>
    public Task<SettingsDto> SetShelfAsync(string code, ShelfPatch i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        code = code.Trim().ToUpperInvariant();
        Rule.Ensure(Locations.IsValid(code) && code.Count(c => c == '-') == 1, "estante.codigo", "El estante va como A-01.");
        Rule.Ensure(await db.Zones.AnyAsync(z => z.Code == Locations.BodegaOf(code), ct), "bodega.no_existe", $"No existe la bodega {Locations.BodegaOf(code)}.");
        var name = string.IsNullOrWhiteSpace(i.Name) ? null : Clip(i.Name, 60);
        var s = await db.Shelves.FirstOrDefaultAsync(x => x.Code == code, ct);
        if (s is null) db.Shelves.Add(s = new Shelf(code, name, i.Levels ?? 1));
        else if (i.Name is not null) s.Name = name;
        if (i.Levels is { } levels)
        {
            Rule.Ensure(levels is >= 1 and <= Shelf.MaxLevels, "estante.niveles", $"Una estantería tiene de 1 a {Shelf.MaxLevels} subdivisiones.");
            if (levels < s.Levels)
            {
                var busy = await BusyCodesAsync(code + "-", ct);
                var high = busy.Select(c => c.Split('-')).Where(p => p.Length == 3 && int.TryParse(p[2], out var lv) && lv > levels)
                    .Select(p => string.Join('-', p)).Order().FirstOrDefault();
                Rule.Ensure(high is null, "estante.ocupado", $"En {high} todavía hay mercancía: muévela antes de quitar esa subdivisión.");
            }
            s.Levels = levels;
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>Quita una estantería vacía.</summary>
    public Task<SettingsDto> RemoveShelfAsync(string code, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        code = code.Trim().ToUpperInvariant();
        var s = await db.Shelves.FirstOrDefaultAsync(x => x.Code == code, ct) ?? throw Rule.NotFound("estante", $"No existe la estantería {code}.");
        await EnsureEmptyAsync(code + "-", $"La estantería {s.Name ?? code}", ct, exact: code);
        db.Shelves.Remove(s);
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>
    /// Empezar de cero: quita todas las estanterías y bodegas vacías. Lo que tiene mercancía o un conteo
    /// abierto se queda, con las estanterías que lo guardan.
    /// </summary>
    public Task<ResetResult> ResetPlacesAsync(CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        var busy = await db.LotPlaces.Where(p => p.Qty > 0).Select(p => p.Code).Distinct().ToListAsync(ct);
        var counting = await db.Counts.Where(c => c.Status == CountStatus.EnCurso).Select(c => c.Shelf).ToListAsync(ct);
        bool InUse(string prefix) => busy.Any(c => c.StartsWith(prefix)) || counting.Any(c => c == prefix.TrimEnd('-') || c.StartsWith(prefix));
        var shelves = await db.Shelves.ToListAsync(ct);
        var goneShelves = shelves.Where(s => !InUse(s.Code + "-")).ToList();
        var zones = await db.Zones.ToListAsync(ct);
        var goneZones = zones.Where(z => !InUse(z.Code + "-")).ToList();
        db.Shelves.RemoveRange(goneShelves);
        db.Zones.RemoveRange(goneZones);
        await db.SaveChangesAsync(ct);
        var kept = zones.Except(goneZones).Select(z => z.Name).Order().ToList();
        return new ResetResult(goneZones.Count, goneShelves.Count, kept, await GetAsync(ct));
    }, ct);

    private async Task<List<string>> BusyCodesAsync(string prefix, CancellationToken ct, string? exact = null) =>
        await db.LotPlaces.Where(p => p.Qty > 0 && (p.Code.StartsWith(prefix) || p.Code == exact)).Select(p => p.Code).Distinct().ToListAsync(ct);

    private async Task EnsureEmptyAsync(string prefix, string what, CancellationToken ct, string? exact = null)
    {
        var busy = await BusyCodesAsync(prefix, ct, exact);
        Rule.Ensure(busy.Count == 0, "bodega.ocupada", $"{what} todavía tiene mercancía ({string.Join(", ", busy.Order().Take(3))}{(busy.Count > 3 ? "…" : "")}): muévela antes de quitarla.");
        var counting = await db.Counts.AnyAsync(c => c.Status == CountStatus.EnCurso && (c.Shelf.StartsWith(prefix) || c.Shelf == exact), ct);
        Rule.Ensure(!counting, "bodega.conteo", $"{what} tiene un conteo abierto: ciérralo primero.");
    }

    private static string Clip(string text, int max) { var t = text.Trim(); return t.Length > max ? t[..max] : t; }
}
