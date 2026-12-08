using AutoStock.Domain.Common;

namespace AutoStock.Domain.Identity;

/// <summary>Tres roles fijos (negocio familiar de una sucursal). Los permisos vienen del rol.</summary>
public enum Role { Admin, Secretaria, Mecanico }

/// <summary>Permisos del sistema. Cada endpoint exige uno (política del mismo nombre).</summary>
public enum Permission
{
    VerCostos,          // costos, utilidad, panel, balance del cliente
    Aprobar,            // bandeja de aprobaciones (también lo que pidió él mismo)
    DescuentoEspecial,  // descuento a un cliente
    Comprar,            // órdenes de compra y proveedores
    Usuarios,           // usuarios y configuración del negocio
    Vender,             // cotizar, enviar, entregar, clientes
    AjustarPrecio,      // precio dentro del límite
    Caja,               // abrir, mover, cerrar, cobrar
    Bodega,             // recibir, ubicar, contar, entregar al Taller
    CrearPieza,         // alta de piezas en el catálogo
    Catalogo,           // buscar y ver disponibilidad
    PedirPieza,         // solicitud de pieza para una orden de trabajo
}

public static class RolePermissions
{
    private static readonly Dictionary<Role, HashSet<Permission>> Map = new()
    {
        [Role.Admin] = [.. Enum.GetValues<Permission>()],
        [Role.Secretaria] =
        [
            Permission.Vender, Permission.AjustarPrecio, Permission.Caja, Permission.Bodega,
            Permission.CrearPieza, Permission.Catalogo, Permission.PedirPieza,
        ],
        [Role.Mecanico] = [Permission.Catalogo, Permission.PedirPieza],
    };

    public static bool Has(Role role, Permission p) => Map[role].Contains(p);
    public static IReadOnlyCollection<Permission> Of(Role role) => Map[role];

    public static string Label(Role role) => role switch
    {
        Role.Admin => "Administrador",
        Role.Secretaria => "Secretaria",
        _ => "Mecánico",
    };
}

public sealed class User : Entity, IAudited
{
    private User() { FullName = Email = SecurityStamp = ""; }

    public User(string fullName, string email, Role role, string? phone, string? title, DateTimeOffset now)
    {
        FullName = fullName.Trim();
        Email = email.Trim().ToLowerInvariant();
        Role = role;
        Phone = phone;
        Title = title;
        IsActive = true;
        SecurityStamp = Guid.NewGuid().ToString("N");
        CreatedAt = now;
    }

    public string FullName { get; private set; }
    public string Email { get; private set; }
    public string? Phone { get; private set; }
    public Role Role { get; private set; }
    /// <summary>Cómo se le conoce en el negocio: "Dueño", "Padre del dueño".</summary>
    public string? Title { get; private set; }
    public bool IsActive { get; private set; }
    public string? PasswordHash { get; private set; }
    /// <summary>Cambia al cambiar la clave, el rol o al desactivar: invalida todas las sesiones.</summary>
    public string SecurityStamp { get; private set; }
    public int FailedLogins { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset? LastLoginAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>Enlace opcional con el trabajador de AutoClient (mecánicos).</summary>
    public string? AutoclientWorkerId { get; private set; }

    public string AuditRef => Email;
    /// <summary>Los Administradores entran con un código por correo además de la clave.</summary>
    public bool RequiresMfa => Role == Role.Admin;

    public bool Can(Permission p) => IsActive && RolePermissions.Has(Role, p);

    public void UpdateProfile(string fullName, string? phone, string? title, string email)
    {
        FullName = fullName.Trim();
        Phone = phone;
        Title = title;
        Email = email.Trim().ToLowerInvariant();
    }

    public void ChangeRole(Role role)
    {
        if (role == Role) return;
        Role = role;
        RotateStamp();
    }

    public void SetActive(bool active)
    {
        if (active == IsActive) return;
        IsActive = active;
        RotateStamp();
    }

    public void SetPassword(string hash)
    {
        PasswordHash = hash;
        FailedLogins = 0;
        LockedUntil = null;
        RotateStamp();
    }

    public void LinkWorker(string? workerId) => AutoclientWorkerId = workerId;

    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    /// <summary>5 intentos fallidos bloquean la cuenta 15 minutos.</summary>
    public void LoginFailed(DateTimeOffset now)
    {
        FailedLogins++;
        if (FailedLogins >= 5)
        {
            LockedUntil = now.AddMinutes(15);
            FailedLogins = 0;
        }
    }

    public void LoginSucceeded(DateTimeOffset now)
    {
        FailedLogins = 0;
        LockedUntil = null;
        LastLoginAt = now;
    }

    public void RotateStamp() => SecurityStamp = Guid.NewGuid().ToString("N");
}

/// <summary>Cuenta del desarrollador. No es usuario del negocio: solo entra a /soporte.</summary>
public sealed class SupportAccount : Entity
{
    private SupportAccount() { Email = Name = PasswordHash = SecurityStamp = ""; }

    public SupportAccount(string email, string name, string passwordHash)
    {
        Email = email.Trim().ToLowerInvariant();
        Name = name;
        PasswordHash = passwordHash;
        IsActive = true;
        SecurityStamp = Guid.NewGuid().ToString("N");
    }

    public string Email { get; private set; }
    public string Name { get; private set; }
    public string PasswordHash { get; private set; }
    public string SecurityStamp { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset? LastLoginAt { get; private set; }

    public void SetPassword(string hash) { PasswordHash = hash; SecurityStamp = Guid.NewGuid().ToString("N"); }
    public void LoginSucceeded(DateTimeOffset now) => LastLoginAt = now;
}

public enum PrincipalType { User, Support }

/// <summary>Sesión con refresh token rotativo (se guarda solo el hash).</summary>
public sealed class Session : Entity
{
    private Session() { RefreshHash = ""; }

    public Session(Guid principalId, PrincipalType type, string refreshHash, DateTimeOffset now, TimeSpan life, string? ip, string? userAgent)
    {
        PrincipalId = principalId;
        PrincipalType = type;
        RefreshHash = refreshHash;
        CreatedAt = now;
        ExpiresAt = now.Add(life);
        Ip = ip;
        UserAgent = userAgent?[..Math.Min(userAgent.Length, 300)];
    }

    public Guid PrincipalId { get; private set; }
    public PrincipalType PrincipalType { get; private set; }
    public string RefreshHash { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    /// <summary>Cuándo se cambió por un refresh nuevo (distinto de cerrar sesión).</summary>
    public DateTimeOffset? RotatedAt { get; private set; }
    public string? Ip { get; private set; }
    public string? UserAgent { get; private set; }

    /// <summary>
    /// Margen para peticiones simultáneas: dos pestañas, o recargar mientras se renovaba, mandan el
    /// mismo refresh casi a la vez. Dentro de este margen no se toma como robo.
    /// </summary>
    public static readonly TimeSpan RotationGrace = TimeSpan.FromSeconds(30);

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
    public void Rotate(DateTimeOffset now)
    {
        if (RevokedAt is not null) return;
        RevokedAt = now;
        RotatedAt = now;
    }
    public bool InRotationGrace(DateTimeOffset now) => RotatedAt is { } r && now - r <= RotationGrace && ExpiresAt > now;
}

/// <summary>Código de 6 dígitos por correo (segundo paso del inicio de sesión).</summary>
public sealed class LoginOtp : Entity
{
    private LoginOtp() { CodeHash = ""; }

    public LoginOtp(Guid principalId, PrincipalType type, string codeHash, DateTimeOffset now)
    {
        PrincipalId = principalId;
        PrincipalType = type;
        CodeHash = codeHash;
        CreatedAt = now;
        ExpiresAt = now.AddMinutes(10);
    }

    public Guid PrincipalId { get; private set; }
    public PrincipalType PrincipalType { get; private set; }
    public string CodeHash { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && ExpiresAt > now && Attempts < 5;
    public void Fail() => Attempts++;
    public void Use(DateTimeOffset now) => UsedAt = now;
}

/// <summary>Equipo de confianza: 30 días sin pedir el código.</summary>
public sealed class TrustedDevice : Entity
{
    private TrustedDevice() { TokenHash = ""; }

    public TrustedDevice(Guid principalId, PrincipalType type, string tokenHash, DateTimeOffset now, string? label)
    {
        PrincipalId = principalId;
        PrincipalType = type;
        TokenHash = tokenHash;
        CreatedAt = now;
        ExpiresAt = now.AddDays(30);
        Label = label?[..Math.Min(label.Length, 200)];
    }

    public Guid PrincipalId { get; private set; }
    public PrincipalType PrincipalType { get; private set; }
    public string TokenHash { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public string? Label { get; private set; }
}

/// <summary>Enlace para crear o restablecer la contraseña. Un solo uso.</summary>
public sealed class PasswordReset : Entity
{
    private PasswordReset() { TokenHash = RequestedByName = ""; }

    public PasswordReset(Guid userId, string tokenHash, DateTimeOffset now, TimeSpan life, Actor by)
    {
        UserId = userId;
        TokenHash = tokenHash;
        CreatedAt = now;
        ExpiresAt = now.Add(life);
        RequestedByType = by.Type;
        RequestedByName = by.Name;
    }

    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }
    public ActorType RequestedByType { get; private set; }
    public string RequestedByName { get; private set; }

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && ExpiresAt > now;
    public void Use(DateTimeOffset now) => UsedAt = now;
}
