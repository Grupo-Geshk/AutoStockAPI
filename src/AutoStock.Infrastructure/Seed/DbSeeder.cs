using System.Text.Json;
using System.Text.Json.Serialization;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Settings;
using AutoStock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AutoStock.Infrastructure.Seed;

/// <summary>
/// Datos de arranque. Solo inserta lo que falta, así que se puede correr en cada inicio sin pisar lo
/// que el negocio ya cambió: configuración, zonas, numeración, unidades de venta, categorías y
/// vehículos (los mismos de la demo).
/// </summary>
public sealed class DbSeeder(AutoStockDbContext db, ILogger<DbSeeder> log) : AutoStock.Application.Abstractions.ITenantSeeder
{
    /// <summary>Vehículos de referencia: son de todos los locales.</summary>
    public async Task SeedGlobalAsync(CancellationToken ct = default)
    {
        if (!await db.VehicleModels.AnyAsync(ct))
            foreach (var (make, models) in Load().Vehicles)
                foreach (var m in models) db.VehicleModels.Add(new VehicleModel(make, m));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Datos iniciales del local actual (el de ITenantContext).</summary>
    public async Task SeedTenantAsync(CancellationToken ct = default)
    {
        // Un local nuevo arranca con Venta, Taller y Cuarentena. Después las bodegas son del local: se pueden
        // quitar todas, así que no se vuelven a crear al reiniciar.
        var fresh = !await db.Business.AnyAsync(ct);
        if (fresh) db.Business.Add(new BusinessSettings());
        if (!await db.Billing.AnyAsync(ct)) db.Billing.Add(new BillingSettings());
        if (!await db.Rules.AnyAsync(ct)) db.Rules.Add(new BusinessRules());

        if (fresh && !await db.Zones.AnyAsync(ct)) db.Zones.AddRange(DefaultZones.Select(z => new Zone(z.Code, z.Kind, z.Name, z.Hint)));

        var seqs = await db.Sequences.Select(s => s.Name).ToListAsync(ct);
        foreach (var s in Sequences.Defaults.Where(s => !seqs.Contains(s.Name)))
            db.Sequences.Add(new Sequence(s.Name, s.Prefix, s.Next, s.Pad));

        var units = await db.SaleUnits.Select(u => u.Name).ToListAsync(ct);
        foreach (var u in SaleUnit.Defaults.Where(u => !units.Contains(u.Name))) db.SaleUnits.Add(new SaleUnit(u.Name, u.AllowsDecimals));

        var seed = Load();
        if (!await db.Categories.AnyAsync(ct))
        {
            var sort = 0;
            foreach (var c in seed.Categories)
            {
                var cat = new Category(c.Id, c.Name) { Examples = c.Examples, Sort = sort++, Shelves = c.Shelves ?? [], Fields = Fields(c.Fields), OemOptional = c.OemOptional };
                foreach (var s in c.Subs ?? [])
                    cat.Subs.Add(new Subcategory(s.Id, c.Id, s.Name) { Shelves = s.Shelves ?? [], Fields = Fields(s.Fields) });
                db.Categories.Add(cat);
            }
        }
        var n = await db.SaveChangesAsync(ct);
        if (n > 0) log.LogInformation("Datos iniciales: {Count} filas nuevas.", n);
    }

    private static readonly Zone[] DefaultZones =
    [
        new("A", ZoneCode.A, "Venta", "Se vende en mostrador y también la usa el Taller."),
        new("B", ZoneCode.B, "Taller", "Reservada para el Taller: no se vende en mostrador."),
        new("C", ZoneCode.C, "Cuarentena", "Devoluciones, dañadas o por revisar: nunca se vende."),
    ];

    private static List<FieldDef> Fields(List<SeedField>? fields) => [.. (fields ?? []).Select(f => new FieldDef
    {
        Key = f.Key,
        Label = f.Label,
        Type = f.Type switch { "measure" => FieldType.Measure, "select" => FieldType.Select, _ => FieldType.Text },
        Required = f.Req,
        Placeholder = f.Placeholder,
        Units = f.Units is { ValueKind: JsonValueKind.Array } a ? [.. a.EnumerateArray().Select(x => x.GetString()!)] : [],
        UnitMm = f.Units switch
        {
            { ValueKind: JsonValueKind.String } => "mm",
            { ValueKind: JsonValueKind.Object } o when o.TryGetProperty("mm", out var mm) => mm.GetString(),
            _ => null,
        },
        UnitIn = f.Units switch
        {
            { ValueKind: JsonValueKind.String } => "in",
            { ValueKind: JsonValueKind.Object } o when o.TryGetProperty("in", out var inch) => inch.GetString(),
            _ => null,
        },
        Options = f.Options ?? [],
    })];

    private static SeedFile Load()
    {
        using var stream = typeof(DbSeeder).Assembly.GetManifestResourceStream("AutoStock.Infrastructure.Seed.catalog.json")
            ?? throw new InvalidOperationException("Falta el recurso Seed/catalog.json.");
        return JsonSerializer.Deserialize<SeedFile>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private sealed record SeedFile(List<SeedCategory> Categories, Dictionary<string, List<string>> Vehicles);
    private sealed record SeedCategory(string Id, string Name, string? Examples, List<string>? Shelves, List<SeedField>? Fields, List<SeedSub>? Subs, bool OemOptional = false);
    private sealed record SeedSub(string Id, string Name, List<string>? Shelves, List<SeedField>? Fields);
    private sealed record SeedField(string Key, string Label, string Type, bool Req, string? Placeholder, JsonElement? Units,
        [property: JsonPropertyName("options")] List<string>? Options);
}
