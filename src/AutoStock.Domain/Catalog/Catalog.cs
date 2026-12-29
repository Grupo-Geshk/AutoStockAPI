using System.Text.RegularExpressions;
using AutoStock.Domain.Common;

namespace AutoStock.Domain.Catalog;

public enum FieldType { Measure, Text, Select }

/// <summary>Campo técnico que pide una categoría o subcategoría (diámetro, rosca, posición…).</summary>
public sealed class FieldDef
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public FieldType Type { get; set; }
    public bool Required { get; set; }
    public string? Placeholder { get; set; }
    /// <summary>Unidades fijas de una medida (["mm"], ["canales", "dientes"]).</summary>
    public List<string> Units { get; set; } = [];
    /// <summary>
    /// Unidad según el sistema de la pieza (métrico o pulgadas). Si hay valor, manda sobre Units:
    /// un diámetro va en "mm" o "in"; el paso de rosca en "mm" o "hilos/pulg".
    /// </summary>
    public string? UnitMm { get; set; }
    public string? UnitIn { get; set; }
    public List<string> Options { get; set; } = [];
}

/// <summary>Categoría editable por Administración. La clave (slug) es estable.</summary>
public sealed class Category : IAudited
{
    private Category() { Id = Name = ""; }
    public Category(string id, string name) { Id = id; Name = name; }
    public string Id { get; private set; }
    public string Name { get; set; }
    public string? Examples { get; set; }
    public int Sort { get; set; }
    /// <summary>Oculta: no se ofrece al crear piezas (categorías de fábrica que el local no usa).</summary>
    public bool Hidden { get; set; }
    /// <summary>
    /// El código OEM no aplica (refrigerantes, aditivos…): un repuesto sin OEM no queda pendiente.
    /// En las demás categorías el OEM se pide; si falta, el repuesto queda con el OEM pendiente.
    /// </summary>
    public bool OemOptional { get; set; }
    /// <summary>Estantes donde suele ir (sugerencia al ubicar).</summary>
    public List<string> Shelves { get; set; } = [];
    public List<FieldDef> Fields { get; set; } = [];
    public List<Subcategory> Subs { get; private set; } = [];
    public string AuditRef => Name;
}

public sealed class Subcategory
{
    private Subcategory() { Id = Name = CategoryId = ""; }
    public Subcategory(string id, string categoryId, string name) { Id = id; CategoryId = categoryId; Name = name; }
    public string Id { get; private set; }
    public string CategoryId { get; private set; }
    public string Name { get; set; }
    public List<string> Shelves { get; set; } = [];
    /// <summary>Quitar un campo no borra lo guardado en las fichas: solo deja de pedirse.</summary>
    public List<FieldDef> Fields { get; set; } = [];
}

/// <summary>Unidad de venta. Litro, galón y metro admiten cantidades con decimales.</summary>
public sealed class SaleUnit
{
    private SaleUnit() { Name = ""; }
    public SaleUnit(string name, bool allowsDecimals) { Name = name; AllowsDecimals = allowsDecimals; }
    public string Name { get; private set; }
    public bool AllowsDecimals { get; private set; }

    public static readonly SaleUnit[] Defaults =
    [
        new("Unidad", false), new("Par", false), new("Juego", false), new("Kit", false),
        new("Litro", true), new("Galón", true), new("Metro", true), new("Caja", false), new("Paquete", false),
    ];
}

public enum ProductStatus { Activo, Borrador, Inactivo }

/// <summary>
/// Ítem del catálogo: una marca de un producto, con su llave (AS-01005), precio y existencias propias.
/// Las marcas de un mismo producto comparten la familia (F-001).
/// </summary>
public sealed class Product : Entity, IAudited
{
    private Product() { Key = Name = FamilyCode = SaleUnit = SpecsJson = ""; }

    public Product(string key, string familyCode, string name, string categoryId, string? subcategoryId, string saleUnit, bool unitDecimals, DateTimeOffset now)
    {
        Key = key;
        FamilyCode = familyCode;
        Name = name.Trim();
        CategoryId = categoryId;
        SubcategoryId = subcategoryId;
        SaleUnit = saleUnit;
        TrackUnits = !unitDecimals;
        Status = ProductStatus.Activo;
        CreatedAt = now;
        SpecsJson = "{}";
    }

    /// <summary>Llave del sistema. Es lo único que ve el cliente en sus documentos.</summary>
    public string Key { get; private set; }
    public string FamilyCode { get; private set; }
    public string Name { get; set; }
    public string? Brand { get; set; }
    public bool BrandPending { get; set; }
    public string CategoryId { get; set; } = "";
    public string? SubcategoryId { get; set; }
    public string SaleUnit { get; set; }
    /// <summary>Piezas contables llevan código por unidad; lo que se vende por litro o metro no.</summary>
    public bool TrackUnits { get; private set; }
    public string? UnitSystem { get; set; }
    public string? Barcode { get; set; }
    /// <summary>Costo de la última compra recibida.</summary>
    public decimal Cost { get; set; }
    public decimal Price { get; set; }
    public decimal MinQty { get; set; }
    public ProductStatus Status { get; set; }
    /// <summary>Pieza especial: el Taller siempre pide aprobación.</summary>
    public bool IsSpecial { get; set; }
    public bool OemPending { get; set; }
    public string? Note { get; set; }
    /// <summary>Ubicación principal sugerida (A-01-2).</summary>
    public string? Location { get; set; }
    public DateTimeOffset? LastCountAt { get; set; }
    /// <summary>Datos técnicos según los campos de la categoría (jsonb).</summary>
    public string SpecsJson { get; set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public List<ProductCode> Codes { get; private set; } = [];
    public List<ProductSupplier> Suppliers { get; private set; } = [];
    public List<Compatibility> Compatibilities { get; private set; } = [];

    public string AuditRef => Key;

    public void EnsureQty(decimal qty)
    {
        Rule.Ensure(qty > 0, "cantidad.invalida", "La cantidad debe ser mayor que cero.");
        Rule.Ensure(!TrackUnits || qty == decimal.Truncate(qty), "cantidad.entera", $"{Key} se vende por {SaleUnit.ToLowerInvariant()}: la cantidad debe ser entera.");
    }

    /// <summary>Una pieza sin precio se queda en borrador: no se puede cotizar.</summary>
    public void Activate()
    {
        Rule.Ensure(Price > 0, "pieza.sin_precio", "La pieza necesita precio de venta para activarse.");
        Status = ProductStatus.Activo;
    }

    public void AddCode(string code, CodeKind kind, string? maker, string relation, string source, Guid? supplierId, Actor by, DateTimeOffset now)
    {
        var norm = ProductCode.Normalize(code);
        if (norm.Length == 0) return;
        if (Codes.Any(c => c.CodeNorm == norm && c.Kind == kind && c.SupplierId == supplierId)) return;
        Codes.Add(new ProductCode(Id, code.Trim(), kind, maker, relation, source, supplierId, by, now));
        if (supplierId is { } sid && Suppliers.All(s => s.SupplierId != sid)) Suppliers.Add(new ProductSupplier(Id, sid));
    }
}

public enum CodeKind { OemPrincipal, OemAdicional, Alterno, Proveedor }
public enum CodeStatus { Pendiente, Verificada, Rechazada }

/// <summary>OEM, alternos y códigos de proveedor. Nunca salen en documentos del cliente.</summary>
public sealed class ProductCode : Entity
{
    private ProductCode() { Code = CodeNorm = Relation = Source = ByName = ""; }

    public ProductCode(Guid productId, string code, CodeKind kind, string? maker, string relation, string source, Guid? supplierId, Actor by, DateTimeOffset now)
    {
        ProductId = productId;
        Code = code;
        CodeNorm = Normalize(code);
        Kind = kind;
        Maker = maker;
        Relation = relation;
        Source = source;
        SupplierId = supplierId;
        Status = CodeStatus.Pendiente;
        ById = by.Id;
        ByName = by.Name;
        CreatedAt = now;
    }

    public Guid ProductId { get; private set; }
    public string Code { get; private set; }
    /// <summary>Sin espacios ni guiones, en mayúsculas: "w 68/3" encuentra "W68/3".</summary>
    public string CodeNorm { get; private set; }
    public CodeKind Kind { get; private set; }
    public string? Maker { get; set; }
    public string Relation { get; set; }
    public string Source { get; set; }
    public Guid? SupplierId { get; private set; }
    public CodeStatus Status { get; set; }
    public string? Note { get; set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static string Normalize(string code) => Regex.Replace(code ?? "", @"[\s\-\./]", "").ToUpperInvariant();
}

public sealed class ProductSupplier
{
    private ProductSupplier() { }
    public ProductSupplier(Guid productId, Guid supplierId) { ProductId = productId; SupplierId = supplierId; }
    public Guid ProductId { get; private set; }
    public Guid SupplierId { get; private set; }
}

public enum CompatStatus { Pendiente, Aprobada, Insuficiente, Incompatible, Suspendida, Universal }

/// <summary>Compatibilidad con un vehículo. Corregir crea una versión nueva; la anterior queda suspendida.</summary>
public sealed class Compatibility : Entity, IAudited
{
    private Compatibility() { Make = Model = ProposedByName = ""; }

    public Compatibility(Guid productId, string make, string model, string? years, string? engine, string? position, string? source, string? evidence, Actor by, DateTimeOffset now, Guid? supersedes = null, int version = 1)
    {
        ProductId = productId;
        Make = make.Trim();
        Model = model.Trim();
        Years = years;
        Engine = engine;
        Position = position;
        Source = source;
        Evidence = evidence;
        Status = CompatStatus.Pendiente;
        ProposedById = by.Id;
        ProposedByName = by.Name;
        ProposedAt = now;
        SupersedesId = supersedes;
        Version = version;
    }

    public Guid ProductId { get; private set; }
    public string Make { get; private set; }
    public string Model { get; private set; }
    /// <summary>Rango de años tal como lo escriben ("2014–2019").</summary>
    public string? Years { get; private set; }
    public string? Engine { get; private set; }
    public string? Position { get; private set; }
    public string? Source { get; private set; }
    /// <summary>Evidencia: foto, catálogo, medida o prueba (texto o enlace al archivo).</summary>
    public string? Evidence { get; private set; }
    public CompatStatus Status { get; private set; }
    public int Version { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public Guid? ProposedById { get; private set; }
    public string ProposedByName { get; private set; }
    public DateTimeOffset ProposedAt { get; private set; }
    public Stamp? Decided { get; private set; }
    public string? DecisionNote { get; private set; }

    public string AuditRef => $"{Make} {Model} {Years}".Trim();

    public void Decide(bool approve, Actor by, DateTimeOffset now, string? note)
    {
        Rule.Ensure(Status == CompatStatus.Pendiente, "compat.decidida", "Esta compatibilidad ya se decidió.");
        Status = approve ? CompatStatus.Aprobada : CompatStatus.Incompatible;
        Decided = by.Now(now);
        DecisionNote = note;
    }

    public void MarkInsufficient(Actor by, DateTimeOffset now, string? note)
    {
        Status = CompatStatus.Insuficiente;
        Decided = by.Now(now);
        DecisionNote = note;
    }

    public void Suspend() => Status = CompatStatus.Suspendida;
}

/// <summary>Lo que se buscó y no había (demanda perdida).</summary>
public sealed class LostDemand : Entity
{
    private LostDemand() { Query = QueryNorm = LastByName = ""; }

    public LostDemand(string query, Actor by, DateTimeOffset now)
    {
        Query = query.Trim();
        QueryNorm = Query.ToLowerInvariant();
        Times = 1;
        LastAt = now;
        LastByName = by.Name;
    }

    public string Query { get; private set; }
    public string QueryNorm { get; private set; }
    public int Times { get; private set; }
    public DateTimeOffset LastAt { get; private set; }
    public string LastByName { get; private set; }

    public void Again(Actor by, DateTimeOffset now) { Times++; LastAt = now; LastByName = by.Name; }
}

/// <summary>Marcas y modelos de vehículos para proponer compatibilidades.</summary>
public sealed class VehicleModel
{
    private VehicleModel() { Make = Model = ""; }
    public VehicleModel(string make, string model) { Make = make; Model = model; }
    public int Id { get; private set; }
    public string Make { get; private set; }
    public string Model { get; private set; }
}
