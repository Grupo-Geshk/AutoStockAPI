using System.Globalization;
using System.Text;
using System.Text.Json;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Catalog;

public sealed record ImportRowResult(int Row, string Name, string? Key, decimal Qty, List<string> Errors);
public sealed record ImportResult(bool Applied, int Rows, int Valid, int Created, decimal Units, List<ImportRowResult> Results);

/// <summary>
/// Carga inicial del catálogo y las existencias desde un CSV (Excel → Guardar como CSV). Acepta ";" o ","
/// como separador y coma o punto decimal. Primero se valida todo; solo si no hay errores se crea, en
/// una sola transacción: o entra todo o no entra nada.
/// </summary>
public sealed class ImportService(IAppDbContext db, CatalogService catalog, InventoryService inventory, IUnitOfWork uow, ICurrentUser me)
{
    public static readonly string[] Columns =
        ["categoria", "subcategoria", "nombre", "marca", "unidad", "costo", "precio", "minimo", "ubicacion", "cantidad", "oem", "alternos", "codigo_barras", "nota"];

    /// <summary>Plantilla con los encabezados y dos ejemplos (punto y coma, como lo abre Excel en español).</summary>
    public static string Template() => string.Join("\r\n",
        string.Join(';', Columns),
        "Filtros;Filtros de aceite;Filtro de aceite;Bosch;Unidad;3,20;6,50;4;A-02-1;12;90915-YZZE1|90915-10003;W 68/3;;",
        "Aceites y lubricantes;Aceite de motor;Aceite 15W-40 a granel;Shell;Litro;3,10;5,75;20;A-05;55,5;;;;Tanque de 200 L") + "\r\n";

    public async Task<ImportResult> ImportAsync(Stream csv, bool apply, CancellationToken ct)
    {
        Guard.Require(me, Permission.Aprobar);
        var rows = Parse(await ReadAllAsync(csv, ct));
        Rule.Ensure(rows.Count > 0, "importar.vacio", "El archivo no tiene filas.");
        Rule.Ensure(rows.Count <= 5000, "importar.grande", "Máximo 5 000 filas por archivo; divídelo en partes.");

        var cats = await db.Categories.AsNoTracking().Include(c => c.Subs).ToListAsync(ct);
        var units = await db.SaleUnits.AsNoTracking().ToListAsync(ct);
        var parsed = new List<(ImportRowResult Result, ProductInput? Input, decimal Qty, string? Location, decimal? Cost)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (row, f) in rows)
        {
            var errors = new List<string>();
            string Get(string col) => f.GetValueOrDefault(col)?.Trim() ?? "";
            var name = Get("nombre");
            if (name.Length == 0) errors.Add("Falta el nombre.");

            var catText = Get("categoria");
            var cat = cats.FirstOrDefault(c => Same(c.Id, catText) || Same(c.Name, catText));
            if (cat is null) errors.Add(catText.Length == 0 ? "Falta la categoría." : $"La categoría \"{catText}\" no existe.");
            var subText = Get("subcategoria");
            var sub = subText.Length == 0 || cat is null ? null : cat.Subs.FirstOrDefault(s => Same(s.Id, subText) || Same(s.Name, subText));
            if (subText.Length > 0 && cat is not null && sub is null) errors.Add($"La subcategoría \"{subText}\" no es de {cat.Name}.");

            var unitText = Get("unidad");
            var unit = unitText.Length == 0 ? units.First(u => u.Name == "Unidad") : units.FirstOrDefault(u => Same(u.Name, unitText));
            if (unit is null) errors.Add($"La unidad \"{unitText}\" no existe.");

            var cost = Num(Get("costo"), "costo", errors);
            var price = Num(Get("precio"), "precio", errors);
            var min = Num(Get("minimo"), "mínimo", errors) ?? 0;
            var qty = Num(Get("cantidad"), "cantidad", errors) ?? 0;
            if (qty < 0 || min < 0 || cost < 0 || price < 0) errors.Add("No se permiten números negativos.");
            if (unit is { AllowsDecimals: false } && qty != decimal.Truncate(qty)) errors.Add($"{unit.Name} no admite decimales en la cantidad.");

            var location = Get("ubicacion").ToUpperInvariant();
            if (location.Length > 0 && !Locations.IsValid(location)) errors.Add($"Ubicación \"{location}\" no válida (ejemplo: A-01-2).");
            if (qty > 0 && location.Length == 0) errors.Add("Con cantidad hace falta la ubicación.");
            if (qty > 0 && location.Length > 0 && Locations.IsValid(location) && Locations.ZoneOf(location) == ZoneCode.C)
                errors.Add("El inventario inicial no entra a Cuarentena (C).");

            var dupKey = $"{name}|{Get("marca")}";
            if (name.Length > 0 && !seen.Add(dupKey)) errors.Add("Fila repetida (mismo nombre y marca).");

            var input = errors.Count > 0 ? null : new ProductInput(name, NullIfEmpty(Get("marca")), Get("marca").Length == 0, cat!.Id, sub?.Id, unit!.Name, null,
                NullIfEmpty(Get("codigo_barras")), cost, price, min, false, Get("oem").Length == 0, NullIfEmpty(Get("nota")), NullIfEmpty(location),
                JsonDocument.Parse("{}").RootElement, Split(Get("oem")), Split(Get("alternos")), null);
            parsed.Add((new ImportRowResult(row, name, null, qty, errors), input, qty, NullIfEmpty(location), cost));
        }

        var valid = parsed.Count(p => p.Input is not null);
        var units_ = parsed.Where(p => p.Input is not null).Sum(p => p.Qty);
        if (!apply || valid < parsed.Count)
            return new ImportResult(false, parsed.Count, valid, 0, units_, [.. parsed.Select(p => p.Result)]);

        // Sin errores: se crea todo en una transacción
        return await uow.InTransactionAsync(async () =>
        {
            var results = new List<ImportRowResult>();
            foreach (var p in parsed)
            {
                var product = await catalog.CreateAsync(p.Input!, ct);
                if (p.Qty > 0)
                    await inventory.InitialStockAsync(new InitialStockInput(product.Id, p.Qty, p.Location!, p.Cost, "Carga inicial"), ct);
                results.Add(p.Result with { Key = product.Key });
            }
            return new ImportResult(true, parsed.Count, valid, results.Count, units_, results);
        }, ct);
    }

    // ---- CSV ------------------------------------------------------------------------------------

    private static async Task<string> ReadAllAsync(Stream s, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('﻿'); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); } // CSV de Excel antiguo (Windows-1252)
    }

    private static List<(int Row, Dictionary<string, string> Fields)> Parse(string text)
    {
        var lines = ReadRecords(text);
        if (lines.Count == 0) return [];
        var header = lines[0].Select(h => Normalize(h)).ToList();
        var missing = new[] { "nombre", "categoria" }.Where(c => !header.Contains(c)).ToList();
        Rule.Ensure(missing.Count == 0, "importar.columnas", $"Faltan columnas: {string.Join(", ", missing)}. Descarga la plantilla.");
        var result = new List<(int, Dictionary<string, string>)>();
        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i].All(string.IsNullOrWhiteSpace)) continue;
            var d = new Dictionary<string, string>();
            for (var c = 0; c < header.Count && c < lines[i].Count; c++) d[header[c]] = lines[i][c];
            result.Add((i + 1, d));
        }
        return result;
    }

    /// <summary>CSV con comillas ("a; b", comillas dobles escapadas). El separador sale de la primera línea.</summary>
    private static List<List<string>> ReadRecords(string text)
    {
        var firstLine = text.Split('\n')[0];
        var sep = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';
        var records = new List<List<string>>();
        var field = new StringBuilder();
        var record = new List<string>();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else field.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == sep) { record.Add(field.ToString()); field.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                record.Add(field.ToString()); field.Clear();
                records.Add(record); record = [];
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || record.Count > 0) { record.Add(field.ToString()); records.Add(record); }
        return records;
    }

    private static decimal? Num(string v, string label, List<string> errors)
    {
        if (v.Length == 0) return null;
        var s = v.Replace("B/.", "").Replace("$", "").Replace(" ", "");
        // "1.234,56" o "1,234.56" o "3,20" o "3.20"
        if (s.Contains(',') && s.Contains('.'))
            s = s.LastIndexOf(',') > s.LastIndexOf('.') ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
        else s = s.Replace(',', '.');
        if (decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var n)) return n;
        errors.Add($"El {label} \"{v}\" no es un número.");
        return null;
    }

    private static List<string> Split(string v) => [.. v.Split(['|', '/', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct()];
    private static string? NullIfEmpty(string v) => v.Length == 0 ? null : v;
    private static bool Same(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.Ordinal);

    private static string Normalize(string s)
    {
        var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c == ' ' ? '_' : c);
        return sb.ToString();
    }
}
