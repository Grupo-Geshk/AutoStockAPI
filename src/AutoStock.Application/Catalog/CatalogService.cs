using System.Text.Json;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Catalog;

public sealed record FieldDto(string Key, string Label, FieldType Type, bool Required, string? Placeholder, List<string>? Units, string? UnitMm, string? UnitIn, List<string> Options);
public sealed record SubcategoryDto(string Id, string Name, List<string> Shelves, List<FieldDto> Fields);
public sealed record CategoryDto(string Id, string Name, string? Examples, int Sort, List<string> Shelves, List<FieldDto> Fields, List<SubcategoryDto> Subs, bool Hidden = false, bool OemOptional = false);
public sealed record CategoryInput(string Id, string Name, string? Examples, int Sort, List<string>? Shelves, bool? Hidden = null, bool? OemOptional = null);
public sealed record SubcategoryInput(string Id, string Name, List<string>? Shelves);
public sealed record FieldsInput(List<FieldDto> Fields);
public sealed record SaleUnitDto(string Name, bool AllowsDecimals);

public sealed record CodeDto(Guid Id, string Code, CodeKind Kind, string? Maker, string Relation, string Source, Guid? SupplierId, CodeStatus Status, string? Note, string By, DateTimeOffset CreatedAt);
public sealed record CompatDto(Guid Id, string Make, string Model, string? Years, string? Engine, string? Position, string? Source, string? Evidence, CompatStatus Status, int Version,
    string ProposedBy, DateTimeOffset ProposedAt, string? DecidedBy, string? DecisionNote);
public sealed record Availability(decimal A, decimal B, decimal C, decimal Counter, decimal Workshop, bool Low);
public sealed record ProductListItem(Guid Id, string Key, string FamilyCode, string Name, string? Brand, string CategoryId, string? SubcategoryId, string SaleUnit, decimal Price,
    decimal? Cost, ProductStatus Status, bool IsSpecial, string? Location, Availability Stock, string? MatchedCode);
public sealed record ProductDto(Guid Id, string Key, string FamilyCode, string Name, string? Brand, bool BrandPending, string CategoryId, string? SubcategoryId, string SaleUnit,
    bool TrackUnits, string? UnitSystem, string? Barcode, decimal? Cost, decimal Price, decimal MinQty, ProductStatus Status, bool IsSpecial, bool OemPending, string? Note,
    string? Location, DateTimeOffset? LastCountAt, JsonElement Specs, List<CodeDto> Codes, List<Guid> Suppliers, List<CompatDto> Compatibilities, Availability Stock,
    List<ProductListItem> Siblings, List<Guid>? Photos = null);
public sealed record ProductInput(string Name, string? Brand, bool BrandPending, string CategoryId, string? SubcategoryId, string SaleUnit, string? UnitSystem, string? Barcode,
    decimal? Cost, decimal? Price, decimal MinQty, bool IsSpecial, bool OemPending, string? Note, string? Location, JsonElement? Specs, List<string>? Oem, List<string>? Alt,
    string? FamilyCode);
public sealed record CodeInput(string Code, CodeKind Kind, string? Maker, string? Relation, string? Source, Guid? SupplierId);
public sealed record CompatInput(string Make, string Model, string? Years, string? Engine, string? Position, string? Source, string? Evidence, Guid? Replaces);
public sealed record LostDemandDto(Guid Id, string Query, int Times, DateTimeOffset LastAt, string LastBy);
public sealed record LostDemandInput(string Query);

/// <summary>Catálogo: categorías editables, piezas (una por marca), códigos, compatibilidades y búsqueda.</summary>
public sealed class CatalogService(IAppDbContext db, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    // ---- Categorías y unidades --------------------------------------------------------------

    public async Task<List<CategoryDto>> CategoriesAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        var cats = await db.Categories.AsNoTracking().Include(c => c.Subs).OrderBy(c => c.Sort).ThenBy(c => c.Name).ToListAsync(ct);
        return [.. cats.Select(ToDto)];
    }

    public Task<CategoryDto> SaveCategoryAsync(CategoryInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        Rule.Ensure(Slug(input.Id) == input.Id && input.Id.Length > 0, "categoria.id", "La clave debe ir en minúsculas y con guiones (filtros-aceite).");
        var c = await db.Categories.Include(x => x.Subs).FirstOrDefaultAsync(x => x.Id == input.Id, ct);
        if (c is null) { c = new Category(input.Id, input.Name.Trim()); db.Categories.Add(c); }
        c.Name = input.Name.Trim(); c.Examples = input.Examples; c.Sort = input.Sort; c.Shelves = input.Shelves ?? c.Shelves;
        if (input.Hidden is { } hidden) c.Hidden = hidden;
        if (input.OemOptional is { } optional && optional != c.OemOptional)
        {
            c.OemOptional = optional;
            // Las piezas sin OEM de la categoría pasan a "no aplica" o vuelven a quedar pendientes
            var withoutOem = await db.Products.Where(p => p.CategoryId == c.Id && !p.Codes.Any(k => k.Kind == CodeKind.OemPrincipal || k.Kind == CodeKind.OemAdicional)).ToListAsync(ct);
            foreach (var p in withoutOem) p.OemPending = !optional;
        }
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }, ct);

    public Task<CategoryDto> SaveSubcategoryAsync(string categoryId, SubcategoryInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        var c = await db.Categories.Include(x => x.Subs).FirstOrDefaultAsync(x => x.Id == categoryId, ct) ?? throw Rule.NotFound("categoria", "No existe esa categoría.");
        var s = c.Subs.FirstOrDefault(x => x.Id == input.Id);
        if (s is null)
        {
            Rule.Ensure(Slug(input.Id) == input.Id && input.Id.Length > 0, "subcategoria.id", "La clave debe ir en minúsculas y con guiones.");
            Rule.Ensure(!await db.Subcategories.AnyAsync(x => x.Id == input.Id, ct), "subcategoria.existe", "Ya existe una subcategoría con esa clave.");
            s = new Subcategory(input.Id, c.Id, input.Name.Trim());
            c.Subs.Add(s);
        }
        s.Name = input.Name.Trim();
        s.Shelves = input.Shelves ?? s.Shelves;
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }, ct);

    /// <summary>Quitar un campo no borra lo que ya tienen guardado las fichas: solo deja de pedirse.</summary>
    public Task<CategoryDto> SetFieldsAsync(string categoryId, string? subId, FieldsInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        Rule.Ensure(input.Fields.Select(f => f.Key).Distinct().Count() == input.Fields.Count, "campos.repetidos", "Hay campos con la misma clave.");
        var c = await db.Categories.Include(x => x.Subs).FirstOrDefaultAsync(x => x.Id == categoryId, ct) ?? throw Rule.NotFound("categoria", "No existe esa categoría.");
        var fields = input.Fields.Select(f => new FieldDef { Key = f.Key, Label = f.Label, Type = f.Type, Required = f.Required, Placeholder = f.Placeholder, Units = f.Units ?? [], UnitMm = f.UnitMm, UnitIn = f.UnitIn, Options = f.Options ?? [] }).ToList();
        if (subId is null) c.Fields = fields;
        else (c.Subs.FirstOrDefault(s => s.Id == subId) ?? throw Rule.NotFound("subcategoria", "No existe esa subcategoría.")).Fields = fields;
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }, ct);

    public async Task<List<SaleUnitDto>> SaleUnitsAsync(CancellationToken ct) =>
        await db.SaleUnits.AsNoTracking().OrderBy(u => u.Name).Select(u => new SaleUnitDto(u.Name, u.AllowsDecimals)).ToListAsync(ct);

    public Task<SaleUnitDto> AddSaleUnitAsync(SaleUnitDto input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        var name = input.Name.Trim();
        if (!await db.SaleUnits.AnyAsync(u => u.Name == name, ct)) db.SaleUnits.Add(new SaleUnit(name, input.AllowsDecimals));
        await db.SaveChangesAsync(ct);
        return input with { Name = name };
    }, ct);

    public async Task<Dictionary<string, List<string>>> VehiclesAsync(CancellationToken ct) =>
        (await db.VehicleModels.AsNoTracking().OrderBy(v => v.Make).ThenBy(v => v.Model).ToListAsync(ct))
        .GroupBy(v => v.Make).ToDictionary(g => g.Key, g => g.Select(v => v.Model).ToList());

    // ---- Búsqueda ------------------------------------------------------------------------------

    /// <summary>Busca por llave, nombre, marca, OEM, alternos, código de barras o código de proveedor.</summary>
    public async Task<Page<ProductListItem>> SearchAsync(string? q, string? categoryId, bool onlyActive, int skip, int take, CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        var query = db.Products.AsNoTracking().AsQueryable();
        if (onlyActive) query = query.Where(p => p.Status != ProductStatus.Inactivo);
        if (!string.IsNullOrWhiteSpace(categoryId)) query = query.Where(p => p.CategoryId == categoryId);
        Dictionary<Guid, string> matched = [];
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().ToLower();
            var norm = ProductCode.Normalize(q);
            var byCode = await db.ProductCodes.AsNoTracking().Where(c => norm.Length >= 3 && c.CodeNorm.Contains(norm)).OrderBy(c => c.CodeNorm).Select(c => new { c.ProductId, c.Code }).Take(200).ToListAsync(ct);
            matched = byCode.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.First().Code);
            var ids = matched.Keys.ToList();
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            query = query.Where(p => ids.Contains(p.Id) || p.Key.ToLower() == text || p.Barcode == q.Trim()
                || words.All(w => p.Name.ToLower().Contains(w) || (p.Brand != null && p.Brand.ToLower().Contains(w)) || p.Key.ToLower().Contains(w)));
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(p => p.Name).ThenBy(p => p.Key).Skip(skip).Take(Math.Clamp(take, 1, 100)).ToListAsync(ct);
        var stock = await AvailabilityAsync([.. rows.Select(r => r.Id)], ct);
        // El código que coincidió solo se muestra al personal (nunca va a documentos del cliente)
        return new Page<ProductListItem>([.. rows.Select(p => ToItem(p, stock, matched.GetValueOrDefault(p.Id)))], total, skip, take);
    }

    public async Task<ProductDto> GetAsync(Guid id, CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        var p = await db.Products.AsNoTracking().Include(x => x.Codes).Include(x => x.Suppliers).Include(x => x.Compatibilities).AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        var siblings = await db.Products.AsNoTracking().Where(x => x.FamilyCode == p.FamilyCode && x.Id != p.Id).ToListAsync(ct);
        var stock = await AvailabilityAsync([p.Id, .. siblings.Select(s => s.Id)], ct);
        var photos = await PhotoIdsAsync([p.Id], ct);
        return ToDto(p, stock, me.Can(Permission.VerCostos), [.. siblings.Select(s => ToItem(s, stock, null))]) with { Photos = photos.GetValueOrDefault(p.Id, []) };
    }

    /// <summary>Ids de las fotos de cada repuesto, la principal primero (sin los bytes).</summary>
    private async Task<Dictionary<Guid, List<Guid>>> PhotoIdsAsync(List<Guid>? ids, CancellationToken ct)
    {
        var q = db.ProductPhotos.AsNoTracking();
        if (ids is not null) q = q.Where(x => ids.Contains(x.ProductId));
        var rows = await q.OrderBy(x => x.ProductId).ThenBy(x => x.Sort).ThenBy(x => x.CreatedAt).Select(x => new { x.ProductId, x.Id }).ToListAsync(ct);
        return rows.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());
    }

    /// <summary>Todas las fichas completas de una vez (la app las carga al abrir).</summary>
    public async Task<List<ProductDto>> AllAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        var ps = await db.Products.AsNoTracking().Include(x => x.Codes).Include(x => x.Suppliers).Include(x => x.Compatibilities).AsSplitQuery()
            .OrderBy(x => x.Key).ToListAsync(ct);
        var stock = await AvailabilityAsync([.. ps.Select(x => x.Id)], ct);
        var costs = me.Can(Permission.VerCostos);
        var photos = await PhotoIdsAsync(null, ct);
        return [.. ps.Select(p => ToDto(p, stock, costs, []) with { Photos = photos.GetValueOrDefault(p.Id, []) })];
    }

    private static ProductDto ToDto(Product p, Dictionary<Guid, Availability> stock, bool costs, List<ProductListItem> siblings)
    {
        return new ProductDto(p.Id, p.Key, p.FamilyCode, p.Name, p.Brand, p.BrandPending, p.CategoryId, p.SubcategoryId, p.SaleUnit, p.TrackUnits, p.UnitSystem, p.Barcode,
            costs ? p.Cost : null, p.Price, p.MinQty, p.Status, p.IsSpecial, p.OemPending, p.Note, p.Location, p.LastCountAt,
            JsonDocument.Parse(p.SpecsJson).RootElement.Clone(),
            [.. p.Codes.OrderBy(c => c.Kind).ThenBy(c => c.CreatedAt).Select(c => new CodeDto(c.Id, c.Code, c.Kind, c.Maker, c.Relation, c.Source, c.SupplierId, c.Status, c.Note, c.ByName, c.CreatedAt))],
            [.. p.Suppliers.Select(s => s.SupplierId)],
            [.. p.Compatibilities.OrderBy(c => c.Make).ThenBy(c => c.Model).Select(ToDto)],
            stock.GetValueOrDefault(p.Id) ?? new Availability(0, 0, 0, 0, 0, p.MinQty > 0),
            siblings);
    }

    /// <summary>Existencias de varias piezas: físico por zona, disponible para mostrador y para el Taller.</summary>
    public async Task<Dictionary<Guid, Availability>> AvailabilityAsync(List<Guid> ids, CancellationToken ct)
    {
        var places = await db.LotPlaces.AsNoTracking().Where(p => p.Qty > 0)
            .Join(db.Lots, p => p.LotId, l => l.Id, (p, l) => new { l.ProductId, p.Zone, p.Qty })
            .Where(x => ids.Contains(x.ProductId))
            .GroupBy(x => new { x.ProductId, x.Zone }).Select(g => new { g.Key.ProductId, g.Key.Zone, Qty = g.Sum(x => x.Qty) }).ToListAsync(ct);
        var res = await db.Reservations.AsNoTracking().Where(r => r.ReleasedAt == null && ids.Contains(r.ProductId))
            .GroupBy(r => new { r.ProductId, r.Kind }).Select(g => new { g.Key.ProductId, g.Key.Kind, Qty = g.Sum(x => x.Qty) }).ToListAsync(ct);
        var mins = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.MinQty, ct);
        return ids.Distinct().ToDictionary(id => id, id =>
        {
            decimal Z(ZoneCode z) => places.Where(x => x.ProductId == id && x.Zone == z).Sum(x => x.Qty);
            decimal R(ReservationKind k) => res.Where(x => x.ProductId == id && x.Kind == k).Sum(x => x.Qty);
            var (a, b, c) = (Z(ZoneCode.A), Z(ZoneCode.B), Z(ZoneCode.C));
            var counter = Math.Max(0, a - R(ReservationKind.Venta) - Math.Max(0, R(ReservationKind.Taller) - b));
            var workshop = Math.Max(0, a + b - R(ReservationKind.Venta) - R(ReservationKind.Taller));
            return new Availability(a, b, c, counter, workshop, workshop < mins.GetValueOrDefault(id));
        });
    }

    // ---- Piezas --------------------------------------------------------------------------------

    /// <summary>
    /// Alta de pieza: llave automática y consecutiva; nace con 0 unidades. Sin precio (o sin costo) queda en
    /// borrador. Otra marca de un producto que ya existe llega con su familia y queda como ítem hermano.
    /// </summary>
    public Task<ProductDto> CreateAsync(ProductInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        await ValidateAsync(input, ct);
        var unit = await db.SaleUnits.FirstOrDefaultAsync(u => u.Name == input.SaleUnit, ct) ?? throw Rule.Invalid("pieza.unidad", "Esa unidad de venta no existe.");
        var family = input.FamilyCode;
        if (family is not null) Rule.Ensure(await db.Products.AnyAsync(p => p.FamilyCode == family, ct), "pieza.familia", "Esa familia no existe.");
        family ??= await seq.NextAsync(Seq.Familia, ct);
        var p = new Product(await seq.NextAsync(Seq.Pieza, ct), family, input.Name, input.CategoryId, input.SubcategoryId, unit.Name, unit.AllowsDecimals, clock.Now);
        Apply(p, input);
        var complete = p.Price > 0 && (p.Cost > 0 || !me.Can(Permission.VerCostos));
        if (!complete) p.Status = ProductStatus.Borrador;
        AddCodes(p, input.Oem, input.Alt);
        db.Products.Add(p);
        db.Log(me, clock.Now, "Catálogo", "alta", nameof(Product), p.Id.ToString(), p.Key, $"Creó la pieza {p.Key} · {p.Name}{(complete ? "" : " (borrador: falta costo o precio)")}.");
        await db.SaveChangesAsync(ct);
        return await GetAsync(p.Id, ct);
    }, ct);

    /// <summary>Completar o corregir la ficha. Los códigos nuevos entran como pendientes de verificar.</summary>
    public Task<ProductDto> UpdateAsync(Guid id, ProductInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        await ValidateAsync(input, ct);
        var p = await db.Products.Include(x => x.Codes).Include(x => x.Suppliers).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        if (input.SaleUnit != p.SaleUnit)
        {
            var hasStock = await db.Lots.AnyAsync(l => l.ProductId == id, ct);
            Rule.Ensure(!hasStock, "pieza.unidad_con_stock", "No se cambia la unidad de venta de una pieza que ya tiene existencias.");
            Rule.Ensure(await db.SaleUnits.AnyAsync(u => u.Name == input.SaleUnit, ct), "pieza.unidad", "Esa unidad de venta no existe.");
        }
        p.Name = input.Name.Trim();
        p.CategoryId = input.CategoryId;
        p.SubcategoryId = input.SubcategoryId;
        p.SaleUnit = input.SaleUnit;
        Apply(p, input);
        AddCodes(p, input.Oem, input.Alt);
        if (p.Status == ProductStatus.Borrador && p.Price > 0) p.Activate();
        await db.SaveChangesAsync(ct);
        return await GetAsync(p.Id, ct);
    }, ct);

    public Task<ProductDto> SetStatusAsync(Guid id, ProductStatus status, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        if (status == ProductStatus.Activo) p.Activate(); else p.Status = status;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }, ct);

    /// <summary>Código alterno de un proveedor. Se permiten varios por proveedor y repetidos en otros ítems: la llave manda.</summary>
    public Task<ProductDto> AddCodeAsync(Guid id, CodeInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        var p = await db.Products.Include(x => x.Codes).Include(x => x.Suppliers).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.Code), "codigo.vacio", "Escribe el código.");
        if (input.SupplierId is { } sid) Rule.Ensure(await db.Suppliers.AnyAsync(s => s.Id == sid, ct), "proveedor.no_existe", "No existe ese proveedor.");
        p.AddCode(input.Code, input.Kind, input.Maker, input.Relation ?? (input.Kind == CodeKind.Proveedor ? "Código del proveedor" : "Equivalencia"),
            input.Source ?? "Por verificar", input.SupplierId, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }, ct);

    public Task<ProductDto> RemoveCodeAsync(Guid id, Guid codeId, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        var code = await db.ProductCodes.FirstOrDefaultAsync(c => c.Id == codeId && c.ProductId == id, ct) ?? throw Rule.NotFound("codigo", "No existe ese código.");
        Rule.Ensure(code.Status != CodeStatus.Verificada || me.Can(Permission.Aprobar), "codigo.verificado", "Un código verificado solo lo quita un Administrador.");
        db.ProductCodes.Remove(code);
        db.Log(me, clock.Now, "Catálogo", "quitar_codigo", nameof(Product), id.ToString(), code.Code, $"Quitó el código {code.Code}.");
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }, ct);

    public Task<ProductDto> VerifyCodeAsync(Guid id, Guid codeId, bool ok, string? note, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        var code = await db.ProductCodes.FirstOrDefaultAsync(c => c.Id == codeId && c.ProductId == id, ct) ?? throw Rule.NotFound("codigo", "No existe ese código.");
        code.Status = ok ? CodeStatus.Verificada : CodeStatus.Rechazada;
        code.Note = note;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }, ct);

    // ---- Compatibilidades -------------------------------------------------------------------

    /// <summary>Propuesta con evidencia; la aprueba Administración. Corregir crea versión nueva y suspende la anterior.</summary>
    public Task<ProductDto> ProposeCompatAsync(Guid id, CompatInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.Make) && !string.IsNullOrWhiteSpace(input.Model), "compat.vehiculo", "Indica marca y modelo.");
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.Source) || !string.IsNullOrWhiteSpace(input.Evidence), "compat.evidencia", "Una compatibilidad necesita fuente o evidencia.");
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        var version = 1;
        if (input.Replaces is { } old)
        {
            var prev = await db.Compatibilities.FirstOrDefaultAsync(c => c.Id == old && c.ProductId == id, ct) ?? throw Rule.NotFound("compat", "No existe esa compatibilidad.");
            prev.Suspend();
            version = prev.Version + 1;
        }
        var c = new Compatibility(id, input.Make, input.Model, input.Years, input.Engine, input.Position, input.Source, input.Evidence, me.Actor, clock.Now, input.Replaces, version);
        db.Compatibilities.Add(c);
        db.RequestApproval(ApprovalKind.Compat, c.Id, p.Key, $"{p.Key} · {c.Make} {c.Model} {c.Years}".Trim(), null, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }, ct);

    // ---- Demanda perdida --------------------------------------------------------------------

    public async Task<List<LostDemandDto>> LostDemandAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        return await db.LostDemand.AsNoTracking().OrderByDescending(x => x.Times).ThenByDescending(x => x.LastAt).Take(100)
            .Select(x => new LostDemandDto(x.Id, x.Query, x.Times, x.LastAt, x.LastByName)).ToListAsync(ct);
    }

    public Task<LostDemandDto> AddLostDemandAsync(LostDemandInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Catalogo);
        var q = input.Query.Trim();
        Rule.Ensure(q.Length >= 2, "demanda.vacia", "Escribe lo que se buscó.");
        var norm = q.ToLowerInvariant();
        var hit = await db.LostDemand.FirstOrDefaultAsync(x => x.QueryNorm == norm, ct);
        if (hit is null) db.LostDemand.Add(hit = new LostDemand(q, me.Actor, clock.Now));
        else hit.Again(me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return new LostDemandDto(hit.Id, hit.Query, hit.Times, hit.LastAt, hit.LastByName);
    }, ct);

    // ---- Apoyo ------------------------------------------------------------------------------

    private async Task ValidateAsync(ProductInput i, CancellationToken ct)
    {
        Rule.Ensure(!string.IsNullOrWhiteSpace(i.Name), "pieza.nombre", "La pieza necesita nombre.");
        Rule.Ensure(i.Price is null or >= 0 && i.Cost is null or >= 0 && i.MinQty >= 0, "pieza.montos", "Precio, costo y mínimo no pueden ser negativos.");
        Rule.Ensure(await db.Categories.AnyAsync(c => c.Id == i.CategoryId, ct), "pieza.categoria", "Esa categoría no existe.");
        if (i.SubcategoryId is { } sid)
            Rule.Ensure(await db.Subcategories.AnyAsync(s => s.Id == sid && s.CategoryId == i.CategoryId, ct), "pieza.subcategoria", "Esa subcategoría no es de la categoría.");
        if (i.Cost is not null) Guard.Require(me, Permission.VerCostos);
        if (i.Location is { } loc) Rule.Ensure(Locations.IsValid(loc.ToUpperInvariant()), "ubicacion.invalida", "Ubicación no válida (ejemplo: A-01-2).");
    }

    private void Apply(Product p, ProductInput i)
    {
        p.Brand = string.IsNullOrWhiteSpace(i.Brand) ? null : i.Brand.Trim();
        p.BrandPending = i.BrandPending;
        p.UnitSystem = i.UnitSystem;
        p.Barcode = string.IsNullOrWhiteSpace(i.Barcode) ? null : i.Barcode.Trim();
        if (i.Cost is { } c && me.Can(Permission.VerCostos)) p.Cost = Money.R2(c);
        if (i.Price is { } pr) p.Price = Money.R2(pr);
        p.MinQty = i.MinQty;
        p.IsSpecial = i.IsSpecial;
        p.OemPending = i.OemPending;
        p.Note = i.Note;
        if (i.Location is { } loc) p.Location = loc.ToUpperInvariant();
        if (i.Specs is { } s) p.SpecsJson = s.ValueKind == JsonValueKind.Object ? s.GetRawText() : "{}";
    }

    private void AddCodes(Product p, List<string>? oem, List<string>? alt)
    {
        var hasMain = p.Codes.Any(c => c.Kind == CodeKind.OemPrincipal);
        foreach (var code in oem ?? [])
        {
            // Al guardar la ficha vuelve la lista completa: un OEM que ya tiene no se repite como adicional
            var norm = ProductCode.Normalize(code);
            if (p.Codes.Any(c => c.CodeNorm == norm && c.Kind is CodeKind.OemPrincipal or CodeKind.OemAdicional)) continue;
            p.AddCode(code, hasMain ? CodeKind.OemAdicional : CodeKind.OemPrincipal, null, hasMain ? "Sustitución" : "Original", "Por verificar", null, me.Actor, clock.Now);
            hasMain = true;
        }
        foreach (var code in alt ?? []) p.AddCode(code, CodeKind.Alterno, null, "Equivalencia", "Sin evidencia todavía", null, me.Actor, clock.Now);
    }

    private ProductListItem ToItem(Product p, Dictionary<Guid, Availability> stock, string? matched) => new(p.Id, p.Key, p.FamilyCode, p.Name, p.Brand, p.CategoryId,
        p.SubcategoryId, p.SaleUnit, p.Price, me.Can(Permission.VerCostos) ? p.Cost : null, p.Status, p.IsSpecial, p.Location,
        stock.GetValueOrDefault(p.Id) ?? new Availability(0, 0, 0, 0, 0, p.MinQty > 0), matched);

    private static CompatDto ToDto(Compatibility c) => new(c.Id, c.Make, c.Model, c.Years, c.Engine, c.Position, c.Source, c.Evidence, c.Status, c.Version,
        c.ProposedByName, c.ProposedAt, c.Decided?.ByName, c.DecisionNote);

    private static FieldDto ToDto(FieldDef f) => new(f.Key, f.Label, f.Type, f.Required, f.Placeholder, f.Units, f.UnitMm, f.UnitIn, f.Options);

    private static CategoryDto ToDto(Category c) => new(c.Id, c.Name, c.Examples, c.Sort, c.Shelves, [.. c.Fields.Select(ToDto)],
        [.. c.Subs.OrderBy(s => s.Name).Select(s => new SubcategoryDto(s.Id, s.Name, s.Shelves, [.. s.Fields.Select(ToDto)]))], c.Hidden, c.OemOptional);

    private static string Slug(string s) => System.Text.RegularExpressions.Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9-]", "");

    /// <summary>
    /// Clave estable a partir de un nombre: "Pastillas de freno" → "pastillas-de-freno". Sin acentos ni
    /// espacios, como las que trae el catálogo de fábrica.
    /// </summary>
    public static string SlugOf(string name)
    {
        var d = name.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch is >= 'a' and <= 'z' or >= '0' and <= '9' ? ch : '-');
        }
        var slug = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "-{2,}", "-").Trim('-');
        if (slug.Length > 50) slug = slug[..50].TrimEnd('-');
        return slug.Length == 0 ? "categoria" : slug;
    }

    // ---- Carga masiva -------------------------------------------------------------------------

    /// <summary>
    /// Alta de pieza dentro de una carga de inventario: las reglas de CreateAsync, sin releer la ficha
    /// (con miles de filas eso es lo que tarda). La categoría, la unidad y los montos ya vienen validados, y
    /// los números de pieza y familia llegan reservados en bloque.
    /// </summary>
    internal Product CreateForImport(ProductInput input, SaleUnit unit, string sku, string familyCode)
    {
        var family = familyCode;
        var p = new Product(sku, family, input.Name, input.CategoryId, input.SubcategoryId, unit.Name, unit.AllowsDecimals, clock.Now);
        Apply(p, input);
        var complete = p.Price > 0 && (p.Cost > 0 || !me.Can(Permission.VerCostos));
        if (!complete) p.Status = ProductStatus.Borrador;
        AddCodes(p, input.Oem, input.Alt);
        db.Products.Add(p);
        return p;
    }

    /// <summary>Precio, costo y mínimo de una pieza que ya existía (opción "actualizar" de la carga).</summary>
    internal static void UpdateForImport(Product p, decimal? cost, decimal? price, decimal? min)
    {
        if (cost is { } c) p.Cost = Money.R2(c);
        if (price is { } pr) p.Price = Money.R2(pr);
        if (min is { } m) p.MinQty = m;
        if (p.Status == ProductStatus.Borrador && p.Price > 0 && p.Cost > 0) p.Activate();
    }
}
