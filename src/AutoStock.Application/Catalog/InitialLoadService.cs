using System.Text.Json;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Purchasing;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Catalog;

// ---- Plan que arma el asistente ------------------------------------------------------------------
//
// El asistente (front) lee el Excel, propone y el Administrador decide: qué categorías se juntan o se
// crean, qué estanterías nacen, qué unidades y proveedores faltan. Lo que llega aquí ya está resuelto.
// Las cosas nuevas se nombran con una referencia "nuevo:…" que este servicio cambia por su id real.

/// <summary>Categoría nueva. Ref: "nuevo:…".</summary>
public sealed record LoadCategory(string Ref, string Name);
/// <summary>Subcategoría nueva dentro de una categoría existente (su id) o nueva (su ref).</summary>
public sealed record LoadSubcategory(string Ref, string CategoryRef, string Name);
public sealed record LoadShelf(string Code, string? Name);
/// <summary>Proveedor nuevo. Ref: "nuevo:…".</summary>
public sealed record LoadSupplier(string Ref, string Name);
public sealed record LoadPlace(string Code, decimal Qty);

public enum LoadMode { Crear, Sumar, Actualizar }

/// <summary>
/// Un repuesto del archivo (una o varias filas juntas). Crear: pieza nueva con sus existencias. Sumar:
/// la pieza ya existía (ExistingId) y solo entran las existencias. Actualizar: cambia precio, costo y mínimo.
/// </summary>
public sealed record LoadProduct(List<int> Rows, LoadMode Mode, Guid? ExistingId, string Name, string? Brand, string CategoryRef, string? SubcategoryRef,
    string SaleUnit, decimal? Cost, decimal? Price, decimal? MinQty, string? Barcode, string? Note, List<string>? Oem, List<string>? Alt, string? SupplierRef,
    List<LoadPlace>? Places);

/// <summary>
/// Group, Part y Parts: un archivo grande llega en partes (cada petición debe terminar en segundos); todas
/// las partes llevan el mismo Group y la configuración completa (lo que ya existe se reutiliza).
/// </summary>
public sealed record LoadPlan(string FileName, List<LoadCategory>? Categories, List<LoadSubcategory>? Subcategories, List<SaleUnitDto>? Units,
    List<LoadShelf>? Shelves, List<LoadSupplier>? Suppliers, List<string>? HideCategories, List<LoadProduct> Products,
    Guid? Group = null, int Part = 1, int Parts = 1);

/// <summary>Resultado de revisar un plan sin aplicarlo.</summary>
public sealed record LoadCheckDto(bool Ok, int Products);

public sealed record LoadSummary(int ProductsCreated, int ProductsUpdated, int StockAdded, int Drafts, decimal Units, decimal Value, int CategoriesCreated,
    int SubcategoriesCreated, int ShelvesCreated, int SuppliersCreated, int UnitsCreated, int CategoriesHidden);

public sealed record LoadBatchDto(Guid Id, string Number, string FileName, string By, DateTimeOffset At, ImportStatus Status, LoadSummary Summary,
    string? UndoneBy, DateTimeOffset? UndoneAt, bool CanUndo, string? UndoBlockedReason, Guid? Group = null, int Part = 1, int Parts = 1);

/// <summary>
/// Carga de inventario desde Excel con el asistente: crea en una sola transacción las categorías,
/// estanterías, unidades y proveedores que hagan falta, los repuestos y sus existencias iniciales. O entra
/// todo o no entra nada. Se puede deshacer mientras nada de lo cargado se haya movido.
/// </summary>
public sealed class InitialLoadService(IAppDbContext db, CatalogService catalog, StockEngine stock, IUnitOfWork uow, ISequenceService seq,
    ICurrentUser me, IClock clock)
{
    public const int MaxProducts = 5000;
    private const string NewPrefix = "nuevo:";

    /// <summary>Lo que guarda la carga para poder deshacerla.</summary>
    private sealed record Created(List<Guid> Products, List<Guid> Lots, List<string> Categories, List<string> Subcategories, List<string> Shelves,
        List<Guid> Suppliers, List<string> Units, List<string> Hidden, List<Previous> Updated);

    private sealed record Previous(Guid Id, decimal Cost, decimal Price, decimal MinQty, ProductStatus Status);

    /// <summary>Señal interna para revertir la revisión sin crear nada.</summary>
    private sealed class CheckOnly : Exception;

    /// <summary>
    /// Revisa el plan completo (todas las partes juntas) con las mismas reglas de la carga, sin crear nada.
    /// El asistente lo llama antes de mandar las partes: si hay errores, no entra ninguna.
    /// </summary>
    public async Task<LoadCheckDto> CheckAsync(LoadPlan plan, CancellationToken ct)
    {
        try { await uow.InTransactionAsync(() => ApplyCoreAsync(plan, check: true, ct), ct); }
        catch (CheckOnly) { }
        return new LoadCheckDto(true, plan.Products.Count);
    }

    public Task<LoadBatchDto> ApplyAsync(LoadPlan plan, CancellationToken ct) => uow.InTransactionAsync(() => ApplyCoreAsync(plan, check: false, ct), ct);

    private async Task<LoadBatchDto> ApplyCoreAsync(LoadPlan plan, bool check, CancellationToken ct)
    {
        Guard.Require(me, Permission.Aprobar);
        Guard.Require(me, Permission.CrearPieza);
        Rule.Ensure(plan?.Products is { Count: > 0 }, "carga.vacia", "No hay repuestos para cargar.");
        Rule.Ensure(plan!.Products.Count <= MaxProducts, "carga.grande", $"Máximo {MaxProducts:N0} repuestos por carga; divide el archivo en partes.");
        Rule.Ensure(plan.Products.All(p => p is not null), "carga.invalida", "La carga trae filas vacías.");

        // Una carga a la vez: dos clics seguidos (o un reintento mientras la primera sigue) esperan aquí y
        // la segunda ve la primera ya guardada.
        if (!check) await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7300001)", ct);

        // El mismo plan ya aplicado (el archivo subido dos veces): no se carga otra vez
        var hash = PlanHash(plan);
        var twin = check ? null : await db.ImportBatches.AsNoTracking().Where(b => b.PlanHash == hash && b.Status == ImportStatus.Aplicada)
            .Select(b => new { b.Number, b.CreatedAt }).FirstOrDefaultAsync(ct);
        if (twin is not null)
            throw new BusinessRuleException("carga.repetida",
                $"Esta misma carga ya se aplicó ({twin.Number}). Revisa Mi perfil → Carga de inventario antes de volver a cargarla.", 409);

        var now = clock.Now;
        var created = new Created([], [], [], [], [], [], [], [], []);
        var errors = new List<string>();

        // ---- Unidades de venta ------------------------------------------------------------
        var units = await db.SaleUnits.ToListAsync(ct);
        foreach (var u in plan.Units ?? [])
        {
            var name = u?.Name?.Trim() ?? "";
            if (name.Length is 0 or > 30) { errors.Add($"Unidad \"{u?.Name}\": el nombre debe tener entre 1 y 30 letras."); continue; }
            if (units.Any(x => Same(x.Name, name))) continue;
            var unit = new SaleUnit(name, u!.AllowsDecimals);
            db.SaleUnits.Add(unit);
            units.Add(unit);
            created.Units.Add(name);
        }

        // ---- Categorías y subcategorías ---------------------------------------------------
        var cats = await db.Categories.Include(c => c.Subs).ToListAsync(ct);
        var takenSubIds = (await db.Subcategories.Select(s => s.Id).ToListAsync(ct)).ToHashSet();
        var catByRef = cats.ToDictionary(c => c.Id, c => c);
        var subByRef = cats.SelectMany(c => c.Subs).ToDictionary(s => s.Id, s => s);
        var sort = cats.Count == 0 ? 0 : cats.Max(c => c.Sort) + 1;

        foreach (var c in plan.Categories ?? [])
        {
            var name = c?.Name?.Trim() ?? "";
            if (c?.Ref is null || !c.Ref.StartsWith(NewPrefix, StringComparison.Ordinal)) { errors.Add($"Categoría \"{name}\": referencia no válida."); continue; }
            if (name.Length is 0 or > 80) { errors.Add($"Categoría \"{name}\": el nombre debe tener entre 1 y 80 letras."); continue; }
            // Si ya existe una con ese nombre, se usa esa (no se duplica)
            var same = cats.FirstOrDefault(x => Same(x.Name, name));
            if (same is not null) { catByRef[c.Ref] = same; continue; }
            var id = Unique(CatalogService.SlugOf(name), cats.Select(x => x.Id).ToHashSet());
            var cat = new Category(id, name) { Sort = sort++ };
            db.Categories.Add(cat);
            cats.Add(cat);
            catByRef[c.Ref] = cat;
            created.Categories.Add(id);
        }

        foreach (var s in plan.Subcategories ?? [])
        {
            var name = s?.Name?.Trim() ?? "";
            if (s?.Ref is null || s.CategoryRef is null || !catByRef.TryGetValue(s.CategoryRef, out var cat)) { errors.Add($"Subcategoría \"{name}\": su categoría no existe."); continue; }
            if (name.Length is 0 or > 80) { errors.Add($"Subcategoría \"{name}\": el nombre debe tener entre 1 y 80 letras."); continue; }
            var same = cat.Subs.FirstOrDefault(x => Same(x.Name, name));
            if (same is not null) { subByRef[s.Ref] = same; continue; }
            var id = Unique(CatalogService.SlugOf(name), takenSubIds);
            takenSubIds.Add(id);
            var sub = new Subcategory(id, cat.Id, name);
            cat.Subs.Add(sub);
            subByRef[s.Ref] = sub;
            created.Subcategories.Add(id);
        }

        // ---- Estanterías ------------------------------------------------------------------
        var shelves = await db.Shelves.ToListAsync(ct);
        var bodegas = (await db.Zones.Select(z => z.Code).ToListAsync(ct)).ToHashSet();
        foreach (var sh in plan.Shelves ?? [])
        {
            var code = sh?.Code?.Trim().ToUpperInvariant() ?? "";
            if (!Locations.IsValid(code) || code.Count(ch => ch == '-') != 1) { errors.Add($"Estante \"{sh?.Code}\": va como A-01."); continue; }
            if (Locations.ZoneOf(code) == ZoneCode.C) { errors.Add($"Estante {code}: la carga no entra a Cuarentena (C)."); continue; }
            if (!bodegas.Contains(Locations.BodegaOf(code))) { errors.Add($"Estante {code}: no existe la bodega {Locations.BodegaOf(code)}."); continue; }
            var name = string.IsNullOrWhiteSpace(sh!.Name) ? null : sh.Name.Trim();
            if (name is { Length: > 60 }) name = name[..60];
            var known = shelves.FirstOrDefault(x => x.Code == code);
            if (known is not null) { if (known.Name is null && name is not null) known.Name = name; continue; }
            var shelf = new Shelf(code, name);
            db.Shelves.Add(shelf);
            shelves.Add(shelf);
            created.Shelves.Add(code);
        }

        // ---- Proveedores ------------------------------------------------------------------
        var supplierByRef = new Dictionary<string, Guid>();
        var suppliers = await db.Suppliers.ToListAsync(ct);
        foreach (var s in suppliers) supplierByRef[s.Id.ToString()] = s.Id;
        foreach (var s in plan.Suppliers ?? [])
        {
            var name = s?.Name?.Trim() ?? "";
            if (s?.Ref is null || name.Length is 0 or > 120) { errors.Add($"Proveedor \"{name}\": el nombre debe tener entre 1 y 120 letras."); continue; }
            var same = suppliers.FirstOrDefault(x => Same(x.Name, name));
            if (same is not null) { supplierByRef[s.Ref] = same.Id; continue; }
            var sup = new Supplier(await seq.NextAsync(Seq.Proveedor, ct), name);
            db.Suppliers.Add(sup);
            suppliers.Add(sup);
            supplierByRef[s.Ref] = sup.Id;
            created.Suppliers.Add(sup.Id);
        }

        // ---- Categorías que el local no usa -----------------------------------------------
        foreach (var id in plan.HideCategories ?? [])
        {
            var cat = cats.FirstOrDefault(c => c.Id == id);
            if (cat is null || cat.Hidden) continue;
            var used = plan.Products.Any(p => catByRef.GetValueOrDefault(p.CategoryRef) == cat) || await db.Products.AnyAsync(p => p.CategoryId == id, ct);
            if (used) continue;
            cat.Hidden = true;
            created.Hidden.Add(id);
        }

        // ---- Repuestos: validar todo antes de crear nada -----------------------------------
        var existingIds = plan.Products.Where(p => p.Mode != LoadMode.Crear).Select(p => p.ExistingId ?? Guid.Empty).Distinct().ToList();
        var existing = await db.Products.Where(p => existingIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var resolved = new List<(LoadProduct P, Category Cat, Subcategory? Sub, SaleUnit Unit, Guid? Supplier, List<LoadPlace> Places)>();
        var seenExisting = new HashSet<Guid>();

        foreach (var p in plan.Products)
        {
            var label = Label(p);
            var before = errors.Count;
            var name = p.Name?.Trim() ?? "";
            if (name.Length == 0) errors.Add($"{label}: falta el nombre.");
            if (name.Length > 200) errors.Add($"{label}: el nombre pasa de 200 letras.");
            if (!catByRef.TryGetValue(p.CategoryRef ?? "", out var cat)) { errors.Add($"{label}: la categoría no existe."); cat = null; }
            Subcategory? sub = null;
            if (p.SubcategoryRef is { Length: > 0 } sref && (!subByRef.TryGetValue(sref, out sub) || cat is null || sub.CategoryId != cat.Id))
                errors.Add($"{label}: la subcategoría no es de esa categoría.");
            var unit = units.FirstOrDefault(u => Same(u.Name, p.SaleUnit ?? ""));
            if (unit is null) errors.Add($"{label}: la unidad \"{p.SaleUnit}\" no existe.");
            if (p.Cost < 0 || p.Price < 0 || p.MinQty < 0) errors.Add($"{label}: no se permiten números negativos.");
            Guid? supplier = null;
            if (p.SupplierRef is { Length: > 0 } supRef)
            {
                if (supplierByRef.TryGetValue(supRef, out var sid)) supplier = sid;
                else errors.Add($"{label}: el proveedor no existe.");
            }

            var places = (p.Places ?? []).Where(x => x is not null && x.Qty != 0).Select(x => x with { Code = (x.Code ?? "").Trim().ToUpperInvariant() }).ToList();
            foreach (var pl in places)
            {
                if (pl.Qty < 0) errors.Add($"{label}: la cantidad no puede ser negativa.");
                else if (!Locations.IsValid(pl.Code)) errors.Add($"{label}: la ubicación \"{pl.Code}\" no es válida (ejemplo: A-01-2).");
                else if (Locations.ZoneOf(pl.Code) == ZoneCode.C) errors.Add($"{label}: la carga no entra a Cuarentena (C).");
                else if (!bodegas.Contains(Locations.BodegaOf(pl.Code))) errors.Add($"{label}: no existe la bodega {Locations.BodegaOf(pl.Code)} (ubicación {pl.Code}).");
                else if (pl.Code.Split('-') is [_, _, var lv] && int.TryParse(lv, out var level)
                         && shelves.FirstOrDefault(x => x.Code == Locations.ShelfOf(pl.Code)) is { } rack && rack.Levels < level)
                    rack.Levels = Math.Min(level, Shelf.MaxLevels);
                var decimals = p.Mode == LoadMode.Crear ? unit?.AllowsDecimals : existing.GetValueOrDefault(p.ExistingId ?? Guid.Empty) is { } ex ? !ex.TrackUnits : null;
                if (decimals == false && pl.Qty != decimal.Truncate(pl.Qty)) errors.Add($"{label}: {unit?.Name ?? "esa unidad"} no admite decimales en la cantidad.");
            }
            if (places.Sum(x => x.Qty) > 100_000) errors.Add($"{label}: la cantidad es demasiado grande.");

            if (p.Mode != LoadMode.Crear && (p.ExistingId is null || !existing.ContainsKey(p.ExistingId.Value)))
                errors.Add($"{label}: el repuesto que ya existía no se encontró.");
            else if (p.Mode != LoadMode.Crear && !seenExisting.Add(p.ExistingId!.Value))
                errors.Add($"{label}: otra fila ya cambia ese mismo repuesto; júntalas en una.");

            if (errors.Count == before) resolved.Add((p, cat!, sub, unit!, supplier, places));
            if (errors.Count >= 20) break;
        }

        if (errors.Count > 0)
            throw new BusinessRuleException("carga.invalida",
                $"No se cargó nada. {string.Join(" ", errors.Take(8))}{(errors.Count > 8 ? $" …y {errors.Count - 8} más." : "")}", 422);
        if (check) throw new CheckOnly();

        // ---- Crear ------------------------------------------------------------------------
        var batches = await db.ImportBatches.CountAsync(ct);
        var fileName = string.IsNullOrWhiteSpace(plan.FileName) ? "archivo" : plan.FileName.Trim();
        if (fileName.Length > 200) fileName = fileName[..200];
        var parts = Math.Clamp(plan.Parts, 1, 1000);
        var batch = new ImportBatch($"CARGA-{batches + 1:000}", fileName, me.Actor, now)
            { PlanHash = hash, GroupId = plan.Group, Part = Math.Clamp(plan.Part, 1, parts), Parts = parts };
        db.ImportBatches.Add(batch);
        var families = new Dictionary<string, string>(StringComparer.Ordinal);

        // Números de pieza, familia y grupo reservados de una vez (uno por uno son miles de consultas)
        var toCreate = resolved.Where(r => r.P.Mode == LoadMode.Crear).ToList();
        var skus = new Queue<string>(await seq.NextManyAsync(Seq.Pieza, toCreate.Count, ct));
        var familyCodes = new Queue<string>(await seq.NextManyAsync(Seq.Familia, toCreate.Select(r => Normalize(r.P.Name)).Distinct().Count(), ct));
        var lotNumbers = new Queue<string>(await seq.NextManyAsync(Seq.Lote,
            resolved.Count(r => r.Places.Count > 0 && r.P.Mode != LoadMode.Actualizar), ct));
        int productsCreated = 0, productsUpdated = 0, stockAdded = 0, drafts = 0, pending = 0;
        decimal totalUnits = 0, totalValue = 0;

        foreach (var (p, cat, sub, unit, supplier, rowPlaces) in resolved)
        {
            Product product;
            StockState state;
            var places = rowPlaces;
            if (p.Mode == LoadMode.Crear)
            {
                // Otra marca del mismo producto en el archivo queda como ítem hermano (misma familia)
                var familyKey = Normalize(p.Name);
                var family = families.GetValueOrDefault(familyKey) ?? familyCodes.Dequeue();
                var input = new ProductInput(p.Name.Trim(), Clean(p.Brand), string.IsNullOrWhiteSpace(p.Brand), cat.Id, sub?.Id, unit.Name, null, Clean(p.Barcode),
                    p.Cost, p.Price, p.MinQty ?? 0, false, (p.Oem ?? []).Count == 0 && !cat.OemOptional, Clean(p.Note), null, null, Codes(p.Oem), Codes(p.Alt), null);
                product = catalog.CreateForImport(input, unit, skus.Dequeue(), family);
                // Una categoría oculta que recibe repuestos vuelve a mostrarse
                if (cat.Hidden && !created.Hidden.Contains(cat.Id)) cat.Hidden = false;
                families[familyKey] = product.FamilyCode;
                if (supplier is { } sid) product.Suppliers.Add(new ProductSupplier(product.Id, sid));
                created.Products.Add(product.Id);
                productsCreated++;
                if (product.Status == ProductStatus.Borrador) drafts++;
                state = new StockState { Product = product, Lots = [], Units = [], Reservations = [] };
            }
            else
            {
                product = existing[p.ExistingId!.Value];
                if (p.Mode == LoadMode.Actualizar)
                {
                    created.Updated.Add(new Previous(product.Id, product.Cost, product.Price, product.MinQty, product.Status));
                    CatalogService.UpdateForImport(product, p.Cost, p.Price, p.MinQty);
                    productsUpdated++;
                    places = [];
                }
                if (places.Count == 0) continue;
                state = await stock.LoadAsync(product.Id, ct);
                stockAdded++;
            }

            // Existencias iniciales: un grupo por repuesto, con una ubicación por fila
            Lot? lot = null;
            var cost = p.Cost ?? product.Cost;
            var lotNumber = places.Count > 0 ? lotNumbers.Dequeue() : null;
            foreach (var pl in places)
            {
                lot = await stock.ReceiveAsync(state, pl.Qty, pl.Code, LotOrigin.Inicial, cost, me.Actor, batch.Number, "Carga inicial", ct,
                    into: lot, supplierId: supplier, lotNumber: lotNumber);
                totalUnits += pl.Qty;
                totalValue += pl.Qty * cost;
            }
            if (lot is not null) created.Lots.Add(lot.Id);

            // Se guarda por tandas: miles de piezas en un solo SaveChanges ocupan demasiada memoria
            if (++pending >= 100)
            {
                await db.SaveChangesAsync(ct);
                // Lo ya guardado no se vuelve a tocar: dejar de seguirlo mantiene rápido cada guardado
                db.ReleaseTracked(Saved);
                pending = 0;
            }
        }

        var summary = new LoadSummary(productsCreated, productsUpdated, stockAdded, drafts, totalUnits, Money.R2(totalValue), created.Categories.Count,
            created.Subcategories.Count, created.Shelves.Count, created.Suppliers.Count, created.Units.Count, created.Hidden.Count);
        batch.ProductsCreated = productsCreated;
        batch.ProductsUpdated = productsUpdated;
        batch.Units = totalUnits;
        batch.Value = Money.R2(totalValue);
        batch.CreatedJson = Json.Write(created);
        batch.SummaryJson = Json.Write(summary);
        db.Log(me, now, "Catálogo", "carga", nameof(ImportBatch), batch.Id.ToString(), batch.Number,
            $"Cargó el inventario desde \"{batch.FileName}\": {productsCreated} repuestos nuevos, {productsUpdated} actualizados, {totalUnits:0.###} unidades" +
            $" (B/.{batch.Value:N2} a costo). {(created.Categories.Count > 0 ? $"{created.Categories.Count} categorías nuevas. " : "")}" +
            $"{(created.Shelves.Count > 0 ? $"{created.Shelves.Count} estantes nuevos." : "")}".TrimEnd());
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(batch, ct);
    }

    public async Task<List<LoadBatchDto>> ListAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Aprobar);
        var list = await db.ImportBatches.AsNoTracking().OrderByDescending(b => b.CreatedAt).Take(200).ToListAsync(ct);
        // Una carga en partes repite su grupo en cada fila: cada parte se revisa una sola vez
        var cache = new Dictionary<Guid, string?>();
        var result = new List<LoadBatchDto>();
        foreach (var b in list) result.Add(await ToDtoAsync(b, ct, cache));
        return result;
    }

    /// <summary>
    /// Borra lo que creó la carga y devuelve lo que cambió. Solo si nada de lo cargado se vendió, movió,
    /// reservó o contó: deshacer nunca debe dejar un documento apuntando a algo que ya no existe.
    /// </summary>
    public Task<LoadBatchDto> UndoAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        var batch = await db.ImportBatches.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw Rule.NotFound("carga", "No existe esa carga.");
        Rule.Ensure(batch.Status == ImportStatus.Aplicada, "carga.deshecha", $"La carga {batch.Number} ya se deshizo.");
        // Un archivo cargado en partes se deshace entero, de la última parte a la primera
        var targets = batch.GroupId is { } g
            ? await db.ImportBatches.Where(b => b.GroupId == g && b.Status == ImportStatus.Aplicada).OrderByDescending(b => b.Part).ThenByDescending(b => b.CreatedAt).ToListAsync(ct)
            : [batch];
        foreach (var b in targets) await UndoOneAsync(b, ct);
        return await ToDtoAsync(batch, ct);
    }, ct);

    private async Task UndoOneAsync(ImportBatch batch, CancellationToken ct)
    {
        var c = Json.Read<Created>(batch.CreatedJson) ?? throw Rule.Invalid("carga.sin_datos", "Esta carga no guardó lo necesario para deshacerla.");
        var blocked = await BlockedReasonAsync(batch, c, ct);
        Rule.Ensure(blocked is null, "carga.en_uso", blocked ?? "");

        await stock.LockAsync(c.Products.Concat(await db.Lots.Where(l => c.Lots.Contains(l.Id)).Select(l => l.ProductId).ToListAsync(ct)), ct);

        // Existencias: unidades (sus eventos se borran en cascada), movimientos y grupos de esta carga
        await db.Units.Where(u => c.Lots.Contains(u.LotId)).ExecuteDeleteAsync(ct);
        await db.Movements.Where(m => m.Ref == batch.Number && m.LotId != null && c.Lots.Contains(m.LotId.Value)).ExecuteDeleteAsync(ct);
        await db.LotPlaces.Where(p => c.Lots.Contains(p.LotId)).ExecuteDeleteAsync(ct);
        await db.Lots.Where(l => c.Lots.Contains(l.Id)).ExecuteDeleteAsync(ct);

        // Repuestos creados (con sus códigos y proveedores)
        await db.ProductCodes.Where(x => c.Products.Contains(x.ProductId)).ExecuteDeleteAsync(ct);
        await db.ProductSuppliers.Where(x => c.Products.Contains(x.ProductId)).ExecuteDeleteAsync(ct);
        await db.Products.Where(p => c.Products.Contains(p.Id)).ExecuteDeleteAsync(ct);

        // Repuestos actualizados: vuelven sus montos
        var prevIds = c.Updated.Select(u => u.Id).ToList();
        var updated = await db.Products.Where(p => prevIds.Contains(p.Id)).ToListAsync(ct);
        foreach (var prev in c.Updated)
            if (updated.FirstOrDefault(p => p.Id == prev.Id) is { } p)
            {
                p.Cost = prev.Cost; p.Price = prev.Price; p.MinQty = prev.MinQty; p.Status = prev.Status;
            }

        // Lo de configuración que creó la carga, si nadie más lo usa
        foreach (var subId in c.Subcategories)
            if (!await db.Products.AnyAsync(p => p.SubcategoryId == subId, ct))
                await db.Subcategories.Where(s => s.Id == subId).ExecuteDeleteAsync(ct);
        foreach (var catId in c.Categories)
            if (!await db.Products.AnyAsync(p => p.CategoryId == catId, ct) && !await db.Subcategories.AnyAsync(s => s.CategoryId == catId, ct))
                await db.Categories.Where(x => x.Id == catId).ExecuteDeleteAsync(ct);
        foreach (var code in c.Shelves)
            if (!await db.LotPlaces.AnyAsync(p => p.Code == code || p.Code.StartsWith(code + "-"), ct))
                await db.Shelves.Where(s => s.Code == code).ExecuteDeleteAsync(ct);
        foreach (var sid in c.Suppliers)
            if (!await db.ProductSuppliers.AnyAsync(x => x.SupplierId == sid, ct) && !await db.PurchaseOrders.AnyAsync(o => o.SupplierId == sid, ct)
                && !await db.Lots.AnyAsync(l => l.SupplierId == sid, ct))
                await db.Suppliers.Where(s => s.Id == sid).ExecuteDeleteAsync(ct);
        foreach (var name in c.Units)
            if (!await db.Products.AnyAsync(p => p.SaleUnit == name, ct))
                await db.SaleUnits.Where(u => u.Name == name).ExecuteDeleteAsync(ct);
        if (c.Hidden.Count > 0)
            foreach (var cat in await db.Categories.Where(x => c.Hidden.Contains(x.Id)).ToListAsync(ct)) cat.Hidden = false;

        batch.MarkUndone(me.Actor, clock.Now);
        db.Log(me, clock.Now, "Catálogo", "carga_deshecha", nameof(ImportBatch), batch.Id.ToString(), batch.Number,
            $"Deshizo la carga {batch.Number} (\"{batch.FileName}\"): se borraron {c.Products.Count} repuestos y sus existencias.");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Por qué no se puede deshacer (null si se puede).</summary>
    private async Task<string?> BlockedReasonAsync(ImportBatch batch, Created c, CancellationToken ct)
    {
        if (batch.Status != ImportStatus.Aplicada) return null;
        var productIds = c.Products.Concat(await db.Lots.AsNoTracking().Where(l => c.Lots.Contains(l.Id)).Select(l => l.ProductId).ToListAsync(ct)).Distinct().ToList();

        // Cualquier movimiento que no sea la entrada de esta carga: venta, traslado, ajuste, conteo…
        var foreign = await db.Movements.AsNoTracking()
            .Where(m => (c.Products.Contains(m.ProductId) || (m.LotId != null && c.Lots.Contains(m.LotId.Value))) && m.Ref != batch.Number)
            .OrderBy(m => m.At).Select(m => new { m.Ref, m.Type }).FirstOrDefaultAsync(ct);
        if (foreign is not null)
            return $"Ya hubo movimientos con lo cargado ({foreign.Ref ?? StockEngine.MovementLabel(foreign.Type).ToLowerInvariant()}). Corrige con un ajuste en Bodega.";
        if (await db.Reservations.AsNoTracking().AnyAsync(r => productIds.Contains(r.ProductId) && r.ReleasedAt == null, ct))
            return "Hay repuestos de esta carga reservados en una cotización o para el Taller.";
        if (await db.Units.AsNoTracking().AnyAsync(u => c.Lots.Contains(u.LotId) && u.Status != UnitStatus.EnBodega, ct))
            return "Algunas unidades de esta carga ya salieron de bodega.";
        if (await db.SalesLines.AsNoTracking().AnyAsync(l => l.ProductId != null && c.Products.Contains(l.ProductId.Value), ct))
            return "Algunos repuestos de esta carga ya están en cotizaciones o ventas.";
        if (await db.PurchaseLines.AsNoTracking().AnyAsync(l => c.Products.Contains(l.ProductId), ct))
            return "Algunos repuestos de esta carga ya están en órdenes de compra.";
        if (await db.CountLines.AsNoTracking().AnyAsync(l => c.Products.Contains(l.ProductId), ct))
            return "Algunos repuestos de esta carga ya se contaron.";
        if (await db.PartRequests.AsNoTracking().AnyAsync(r => c.Products.Contains(r.ProductId), ct))
            return "El Taller ya pidió repuestos de esta carga.";
        if (await db.Compatibilities.AsNoTracking().AnyAsync(x => c.Products.Contains(x.ProductId), ct))
            return "Ya se registraron compatibilidades en repuestos de esta carga.";
        if (await db.Adjustments.AsNoTracking().AnyAsync(a => c.Products.Contains(a.ProductId), ct))
            return "Hay ajustes de inventario en repuestos de esta carga.";
        if (await db.ImportBatches.AsNoTracking().AnyAsync(b => b.Status == ImportStatus.Aplicada && b.CreatedAt > batch.CreatedAt
                && (batch.GroupId == null || b.GroupId != batch.GroupId), ct))
            return "Hay una carga más reciente: deshazla primero.";
        return null;
    }

    private async Task<LoadBatchDto> ToDtoAsync(ImportBatch b, CancellationToken ct, Dictionary<Guid, string?>? cache = null)
    {
        var summary = Json.Read<LoadSummary>(b.SummaryJson) ?? new LoadSummary(b.ProductsCreated, b.ProductsUpdated, 0, 0, b.Units, b.Value, 0, 0, 0, 0, 0, 0);
        string? blocked = null;
        if (b.Status == ImportStatus.Aplicada)
        {
            // En una carga por partes, cualquier parte en uso impide deshacer el grupo
            var group = b.GroupId is { } g
                ? await db.ImportBatches.AsNoTracking().Where(x => x.GroupId == g && x.Status == ImportStatus.Aplicada).ToListAsync(ct)
                : [b];
            foreach (var x in group)
            {
                if (cache is null || !cache.TryGetValue(x.Id, out blocked))
                {
                    blocked = Json.Read<Created>(x.CreatedJson) is { } c ? await BlockedReasonAsync(x, c, ct) : "Esta carga no guardó lo necesario para deshacerla.";
                    if (cache is not null) cache[x.Id] = blocked;
                }
                if (blocked is not null) break;
            }
        }
        return new LoadBatchDto(b.Id, b.Number, b.FileName, b.ByName, b.CreatedAt, b.Status, summary, b.Undone?.ByName, b.Undone?.At,
            b.Status == ImportStatus.Aplicada && blocked is null, blocked, b.GroupId, b.Part, b.Parts);
    }

    // ---- Ayudas -------------------------------------------------------------------------------

    /// <summary>Lo que una carga crea por repuesto (las categorías, unidades, estantes y proveedores se siguen usando).</summary>
    private static bool Saved(object e) => e is Product or ProductCode or ProductSupplier or Lot or LotPlace or StockUnit or UnitEvent or StockMovement
        or Domain.Audit.AuditEntry;

    /// <summary>Huella del plan: el mismo archivo con las mismas decisiones da la misma huella.</summary>
    private static string PlanHash(LoadPlan plan) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(plan with { FileName = "", Group = null })));

    private static string Label(LoadProduct p)
    {
        var rows = p.Rows ?? [];
        var where = rows.Count switch { 0 => "", 1 => $"Fila {rows[0]}", _ => $"Filas {string.Join(", ", rows.Take(3))}{(rows.Count > 3 ? "…" : "")}" };
        var name = string.IsNullOrWhiteSpace(p.Name) ? "" : $" ({p.Name.Trim()})";
        return where.Length == 0 ? $"\"{p.Name}\"" : where + name;
    }

    private static string Unique(string slug, HashSet<string> taken)
    {
        var id = slug;
        for (var n = 2; taken.Contains(id); n++) id = $"{slug}-{n}";
        taken.Add(id);
        return id;
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    private static List<string> Codes(List<string>? v) => [.. (v ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
    private static bool Same(string a, string b) => Normalize(a) == Normalize(b);

    private static string Normalize(string s)
    {
        var d = s.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in d)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark && !char.IsWhiteSpace(ch)) sb.Append(ch);
        return sb.ToString();
    }
}
