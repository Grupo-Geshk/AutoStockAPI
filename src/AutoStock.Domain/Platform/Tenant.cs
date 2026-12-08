using AutoStock.Domain.Common;

namespace AutoStock.Domain.Platform;

public enum TenantStatus { Activo, Suspendido }

/// <summary>
/// Un autorepuesto que usa Auto Stock. Cada fila del negocio (piezas, ventas, caja, usuarios…) lleva
/// su tenant_id; nadie ve datos de otro local. Los crea y suspende el superadmin desde /control.
/// </summary>
public sealed class Tenant : Entity
{
    /// <summary>El local que ya existía antes de haber varios: recibe todos los datos anteriores.</summary>
    public static readonly Guid DefaultId = new("00000000-0000-0000-0000-000000000001");

    private Tenant() { Name = ""; }

    public Tenant(string name, DateTimeOffset now, Guid? id = null)
    {
        Id = id ?? Guid.CreateVersion7();
        Rename(name);
        Status = TenantStatus.Activo;
        CreatedAt = now;
    }

    public string Name { get; private set; }
    public TenantStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? Notes { get; private set; }

    public bool IsActive => Status == TenantStatus.Activo;

    public void Rename(string name)
    {
        Rule.Ensure(!string.IsNullOrWhiteSpace(name), "local.nombre", "Escribe el nombre del autorepuesto.");
        Name = name.Trim();
    }

    public void SetStatus(TenantStatus status) => Status = status;
    public void SetNotes(string? notes) => Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
}
