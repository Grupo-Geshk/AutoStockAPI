using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Settings;

public sealed record BusinessDto(string TradeName, string ShortName, string LegalName, string Activity, string Phone, string Whatsapp, string Email, string Address,
    string District, string Province, string Hours, bool SupportAccessEnabled);
public sealed record BillingDto(string Ruc, string Dv, TaxpayerType Taxpayer, bool ItbmsRegistered, decimal ItbmsRate, string? PacProvider, string Branch, string Point,
    string InvoiceSeries, string PaymentTerms, string Footer, string Currency);
public sealed record RulesDto(decimal PriceLimitPct, decimal PriceLimitAmount, decimal WorkshopThreshold, decimal SpecialOrderMinDepositPct, decimal CashOpening,
    decimal CashDiffLimit, decimal CashCap, int QuoteValidDays, int QuoteReserveDays);
public sealed record ZoneDto(ZoneCode Code, string Name, string Hint);
public sealed record ShelfDto(string Code, string? Name);
public sealed record SettingsDto(BusinessDto Business, BillingDto Billing, RulesDto Rules, List<ZoneDto> Zones, List<ShelfDto> Shelves);

/// <summary>Configuración del negocio: datos, facturación, reglas, zonas y estantes. La edita un Administrador.</summary>
public sealed class SettingsService(IAppDbContext db, IUnitOfWork uow, ICurrentUser me)
{
    public async Task<SettingsDto> GetAsync(CancellationToken ct)
    {
        var b = await db.Business.AsNoTracking().SingleAsync(ct);
        var f = await db.Billing.AsNoTracking().SingleAsync(ct);
        var r = await db.Rules.AsNoTracking().SingleAsync(ct);
        var zones = await db.Zones.AsNoTracking().OrderBy(z => z.Code).Select(z => new ZoneDto(z.Code, z.Name, z.Hint)).ToListAsync(ct);
        var shelves = await db.Shelves.AsNoTracking().OrderBy(s => s.Code).Select(s => new ShelfDto(s.Code, s.Name)).ToListAsync(ct);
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

    /// <summary>Solo cambia el nombre y la ayuda: las reglas de cada zona no cambian.</summary>
    public Task<SettingsDto> SetZoneAsync(ZoneCode code, ZoneDto i, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        var z = await db.Zones.SingleAsync(x => x.Code == code, ct);
        z.Name = i.Name.Trim();
        z.Hint = i.Hint.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);

    /// <summary>Nombre de una estantería. Sin nombre, se quita y se usa el de siempre.</summary>
    public Task<SettingsDto> SetShelfAsync(string code, string? name, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Usuarios);
        code = code.ToUpperInvariant();
        Rule.Ensure(Locations.IsValid(code) && code.Count(c => c == '-') == 1, "estante.codigo", "El estante va como A-01.");
        var s = await db.Shelves.FirstOrDefaultAsync(x => x.Code == code, ct);
        if (string.IsNullOrWhiteSpace(name)) { if (s is not null) db.Shelves.Remove(s); }
        else if (s is null) db.Shelves.Add(new Shelf(code, name.Trim()));
        else s.Name = name.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }, ct);
}
