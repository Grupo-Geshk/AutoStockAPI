using AutoStock.Domain.Common;

namespace AutoStock.Domain.Clients;

public enum ClientKind { Natural, Juridica, Extranjero }
public enum ClientOrigin { Manual, Taller }

public sealed class Address
{
    public string? Province { get; set; }
    public string? District { get; set; }
    public string? Corregimiento { get; set; }
    public string? Line { get; set; }

    public override string ToString() => string.Join(", ", new[] { Line, Corregimiento, District }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>
/// Cliente del autorepuesto. Los del Taller se copian de AutoClient (autoclient_id evita duplicarlos);
/// desde ahí la copia es nuestra y se edita aquí.
/// </summary>
public sealed class Client : Entity, IAudited
{
    private Client() { Code = Name = ""; }

    public Client(string code, string name, ClientKind kind, DateTimeOffset now)
    {
        Code = code;
        Name = name.Trim();
        Kind = kind;
        Since = now;
        Origin = ClientOrigin.Manual;
        Address = new Address();
    }

    public string Code { get; private set; }
    public ClientKind Kind { get; set; }
    public string Name { get; set; }
    public string? TradeName { get; set; }
    /// <summary>cedula | ruc | pasaporte.</summary>
    public string? DocType { get; set; }
    public string? Doc { get; set; }
    public string? Dv { get; set; }
    /// <summary>Tipo de receptor para la factura electrónica (consumidor_final, contribuyente…).</summary>
    public string? Receiver { get; set; }
    public List<string> Phones { get; set; } = [];
    public string? Email { get; set; }
    public Address Address { get; set; } = new();
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    /// <summary>whatsapp | correo | llamada.</summary>
    public string? Channel { get; set; }
    public bool OptIn { get; set; }
    public string? Notes { get; set; }
    /// <summary>Vehículos tal como se describen ("Toyota Hilux 2019 · BX4521").</summary>
    public List<string> Vehicles { get; set; } = [];
    public ClientOrigin Origin { get; private set; }
    public string? AutoclientId { get; private set; }
    public DateTimeOffset? ImportedAt { get; private set; }
    /// <summary>Cliente de mostrador genérico (consumidor final sin datos).</summary>
    public bool IsGeneric { get; set; }
    public DateTimeOffset Since { get; private set; }
    /// <summary>Historial traído del sistema anterior (compras, gastado, costo), jsonb.</summary>
    public string? LegacyJson { get; set; }

    public string AuditRef => Code;

    public static Client FromTaller(string code, string autoclientId, string name, string? phone, string? email, string? address, IEnumerable<string> vehicles, DateTimeOffset now)
    {
        var c = new Client(code, name, ClientKind.Natural, now)
        {
            Origin = ClientOrigin.Taller,
            AutoclientId = autoclientId,
            ImportedAt = now,
            Email = email,
            Phones = string.IsNullOrWhiteSpace(phone) ? [] : [phone],
            Vehicles = [.. vehicles],
        };
        c.Address.Line = address;
        return c;
    }

    public void AddVehicle(string vehicle)
    {
        vehicle = vehicle.Trim();
        if (vehicle.Length > 0 && !Vehicles.Contains(vehicle)) Vehicles = [.. Vehicles, vehicle];
    }
}
