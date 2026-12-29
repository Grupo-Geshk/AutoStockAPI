using AutoStock.Domain.Common;

namespace AutoStock.Domain.Settings;

/// <summary>Datos del negocio (una sola fila). Salen en la factura y en los enlaces al cliente.</summary>
public sealed class BusinessSettings : IAudited
{
    public const int SingletonId = 1;
    public int Id { get; private set; } = SingletonId;
    public string TradeName { get; set; } = "Auto Repuestos y Servicios Diógenes";
    public string ShortName { get; set; } = "Diógenes";
    public string LegalName { get; set; } = "Auto Servicios Diógenes";
    public string Activity { get; set; } = "Ventas al por menor de partes, piezas y accesorios de vehículos y automotores";
    public string Phone { get; set; } = "+507 6623-8950";
    public string Whatsapp { get; set; } = "+507 6623-8950";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "Los Anastacios, Urbanización Rincón Largo, Calle Principal, Casa 2X";
    public string District { get; set; } = "Dolega";
    public string Province { get; set; } = "Chiriquí";
    public string Hours { get; set; } = "Lun a vie 8:00–17:30 · sáb 8:00–12:00";
    /// <summary>El Administrador puede quitarle el acceso a Soporte (desarrollador).</summary>
    public bool SupportAccessEnabled { get; set; } = true;
    public string AuditRef => "Datos del negocio";
}

public enum TaxpayerType { Natural, Juridica }

/// <summary>Datos de facturación. El PAC queda abierto: sin PAC la factura se numera internamente.</summary>
public sealed class BillingSettings : IAudited
{
    public const int SingletonId = 1;
    public int Id { get; private set; } = SingletonId;
    public string Ruc { get; set; } = "4-248-714";
    public string Dv { get; set; } = "18";
    public TaxpayerType Taxpayer { get; set; } = TaxpayerType.Natural;
    public bool ItbmsRegistered { get; set; } = true;
    /// <summary>Tasa del ITBMS como fracción (0.07).</summary>
    public decimal ItbmsRate { get; set; } = 0.07m;
    public string? PacProvider { get; set; }
    public string Branch { get; set; } = "0000";
    public string Point { get; set; } = "001";
    public string InvoiceSeries { get; set; } = "FE";
    public string PaymentTerms { get; set; } = "Contado";
    public string Footer { get; set; } = "Gracias por su compra. Garantía según el fabricante; conserve esta factura.";
    public string Currency { get; set; } = "B/.";
    public string AuditRef => "Datos de facturación";
}

/// <summary>Reglas que la demo tiene en código. Aquí las edita un Administrador sin programar.</summary>
public sealed class BusinessRules : IAudited
{
    public const int SingletonId = 1;
    public int Id { get; private set; } = SingletonId;
    /// <summary>Cambio de precio sin aprobación: hasta 15 % y B/.5 por unidad a la vez.</summary>
    public decimal PriceLimitPct { get; set; } = 0.15m;
    public decimal PriceLimitAmount { get; set; } = 5m;
    /// <summary>Una OT que acumula este costo en piezas pide aprobación.</summary>
    public decimal WorkshopThreshold { get; set; } = 100m;
    public decimal SpecialOrderMinDepositPct { get; set; } = 0.5m;
    public decimal CashOpening { get; set; } = 150m;
    public decimal CashDiffLimit { get; set; } = 5m;
    public decimal CashCap { get; set; } = 1000m;
    public int QuoteValidDays { get; set; } = 7;
    public int QuoteReserveDays { get; set; } = 5;
    public string AuditRef => "Reglas del negocio";
}

/// <summary>Tipo de bodega. Las reglas son fijas: A se vende, B es solo del Taller, C es Cuarentena.</summary>
public enum ZoneCode { A, B, C }

/// <summary>
/// Bodega (zona) del local. Su código empieza con la letra de su tipo: A, B y C son las de siempre;
/// las que se agregan llevan número (A2, A3, B2…). El nombre y la ayuda se pueden cambiar.
/// </summary>
public sealed class Zone
{
    private Zone() { Code = Name = Hint = ""; }
    public Zone(string code, ZoneCode kind, string name, string hint) { Code = code.ToUpperInvariant(); Kind = kind; Name = name; Hint = hint; }
    public string Code { get; private set; }
    public ZoneCode Kind { get; private set; }
    public string Name { get; set; }
    public string Hint { get; set; }

    /// <summary>A, B y C vienen con el sistema: se renombran pero no se borran.</summary>
    public bool IsBase => Code.Length == 1;

    /// <summary>A: se vende y la usa el Taller. B: exclusiva del Taller. C: Cuarentena, nunca se vende.</summary>
    public static bool SellsAtCounter(ZoneCode z) => z == ZoneCode.A;
    public static bool ServesWorkshop(ZoneCode z) => z is ZoneCode.A or ZoneCode.B;
}

/// <summary>Estantería (A-01, A2-03). El nombre es opcional; Levels son sus subdivisiones (A-01-1 … A-01-n).</summary>
public sealed class Shelf
{
    public const int MaxLevels = 30;
    private Shelf() { Code = ""; }
    public Shelf(string code, string? name, int levels = 1) { Code = code.ToUpperInvariant(); Name = name; Levels = Math.Clamp(levels, 1, MaxLevels); }
    public string Code { get; private set; }
    public string? Name { get; set; }
    public int Levels { get; set; } = 1;
    public ZoneCode Zone => Locations.ZoneOf(Code);
    public string Bodega => Locations.BodegaOf(Code);
}

public static class Locations
{
    /// <summary>A-01-2 → estante A-01, tipo A. A2-01-2 → bodega A2, también de tipo A.</summary>
    public static ZoneCode ZoneOf(string code) => code.Length > 0 && Enum.TryParse<ZoneCode>(code[..1], true, out var z)
        ? z
        : throw Rule.Invalid("ubicacion.invalida", $"La ubicación {code} no es válida.");

    public static string ShelfOf(string code) => string.Join('-', code.Split('-').Take(2));

    /// <summary>A2-01-3 → A2 (la bodega).</summary>
    public static string BodegaOf(string code) => code.Split('-')[0].ToUpperInvariant();

    public static bool IsBodega(string code) =>
        System.Text.RegularExpressions.Regex.IsMatch(code, @"^[ABC]([2-9]|[1-9]\d)?$");

    public static bool IsValid(string code) =>
        System.Text.RegularExpressions.Regex.IsMatch(code, @"^[ABC]([2-9]|[1-9]\d)?-\d{2}(-\d{1,2})?$");

    /// <summary>Ubicación por defecto cuando no se indicó (la de la ficha si es de esa zona).</summary>
    public static string DefaultFor(string? productLocation, ZoneCode zone) =>
        productLocation is { } loc && IsValid(loc) && ZoneOf(loc) == zone ? loc : zone switch
        {
            ZoneCode.A => "A-01",
            ZoneCode.B => "B-01",
            _ => "C-01",
        };
}

/// <summary>Numeración de documentos. Se toma con bloqueo de fila: sin huecos.</summary>
public sealed class Sequence
{
    private Sequence() { Name = Prefix = ""; }
    public Sequence(string name, string prefix, long next, int pad) { Name = name; Prefix = prefix; Next = next; Pad = pad; }
    public string Name { get; private set; }
    public string Prefix { get; private set; }
    public long Next { get; private set; }
    public int Pad { get; private set; }
}

public static class Sequences
{
    public const string Cotizacion = "cotizacion";
    public const string Venta = "venta";
    public const string Factura = "factura";
    public const string Lote = "lote";
    public const string Conteo = "conteo";
    public const string Ajuste = "ajuste";
    public const string Pedido = "pedido";
    public const string Compra = "compra";
    public const string Gasto = "gasto";
    public const string Taller = "taller";
    public const string Devolucion = "devolucion";
    public const string Garantia = "garantia";
    public const string Caja = "caja";
    public const string MovCaja = "movcaja";
    public const string Pieza = "pieza";
    public const string Familia = "familia";
    public const string Cliente = "cliente";
    public const string Proveedor = "proveedor";
    public const string Nota = "nota";

    /// <summary>Valores iniciales: continúan la numeración de la demo.</summary>
    public static readonly Sequence[] Defaults =
    [
        new(Cotizacion, "C", 2300, 4),
        new(Venta, "V", 10500, 5),
        new(Factura, "FAC", 1, 6),
        new(Lote, "L", 1, 4),
        new(Conteo, "CT", 1, 4),
        new(Ajuste, "AJ", 1, 4),
        new(Pedido, "PE", 1, 4),
        new(Compra, "OC", 1, 4),
        new(Gasto, "G", 1, 4),
        new(Taller, "ST", 1, 4),
        new(Devolucion, "DV", 1, 4),
        new(Garantia, "GP", 1, 4),
        new(Caja, "CJ", 1, 4),
        new(MovCaja, "MC", 1, 4),
        new(Pieza, "AS", 1001, 5),
        new(Familia, "F", 1, 3),
        new(Cliente, "CL", 1, 4),
        new(Proveedor, "PR", 1, 3),
        new(Nota, "NC", 1, 4),
    ];
}
