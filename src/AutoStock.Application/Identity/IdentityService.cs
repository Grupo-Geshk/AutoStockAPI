using System.Net;
using System.Security.Cryptography;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Identity;

public sealed record LoginInput(string Email, string Password, string? DeviceToken);
public sealed record OtpInput(Guid ChallengeId, string Code, bool TrustDevice);
public sealed record SetPasswordInput(string Token, string Password);
public sealed record ChangePasswordInput(string Current, string Password);
public sealed record UserInput(string FullName, string Email, Role Role, string? Phone, string? Title);
public sealed record UserPatch(string? FullName, string? Email, Role? Role, string? Phone, string? Title, bool? Active, string? AutoclientWorkerId);

public sealed record MeDto(Guid Id, string Name, string? Email, Role? Role, string RoleLabel, string? Title, bool IsSupport, List<Permission> Permissions, string? Local = null);
/// <summary>Resultado del inicio de sesión: tokens, o el reto del código por correo.</summary>
public sealed record AuthResult(bool MfaRequired, Guid? ChallengeId, string? AccessToken, DateTimeOffset? ExpiresAt, string? RefreshToken, string? DeviceToken, MeDto? Me);
public sealed record UserDto(Guid Id, string FullName, string Email, string? Phone, Role Role, string RoleLabel, string? Title, bool IsActive, bool HasPassword,
    DateTimeOffset? LastLoginAt, DateTimeOffset CreatedAt, string? AutoclientWorkerId);
public sealed record AccessLogDto(long Id, DateTimeOffset At, string By, string Action, string? Target, string? Detail);

/// <summary>
/// Inicio de sesión, sesiones y usuarios. No hay registro abierto: las cuentas las crea un Administrador
/// o Soporte. Al crearla, la persona recibe un enlace para poner su contraseña (nadie la ve).
/// </summary>
public sealed class IdentityService(IAppDbContext db, IUnitOfWork uow, IPasswordHasher hasher, ITokenService tokens, IEmailSender email,
    ICurrentUser me, IClock clock, AppOptions app, ITenantContext tenants)
{
    public const int MinPasswordLength = 10;

    // ---- Sesión -----------------------------------------------------------------------------

    public Task<AuthResult> LoginAsync(LoginInput input, string? ip, string? userAgent, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        var now = clock.Now;
        var mail = input.Email.Trim().ToLowerInvariant();
        // El correo es único en todo el sistema: dice a qué local pertenece la persona
        var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == mail, ct);
        // Mismo mensaje si el correo no existe o la clave falla (no revela qué cuentas hay)
        var invalid = new BusinessRuleException("auth.invalido", "Correo o contraseña incorrectos.", 401);
        if (user is null)
        {
            // La cuenta del panel de control no entra por aquí: con su contraseña correcta se le indica dónde entrar
            var support = await db.SupportAccounts.FirstOrDefaultAsync(a => a.Email == mail, ct);
            if (support is not null && support.IsActive && hasher.Verify(support.PasswordHash, input.Password))
                throw new BusinessRuleException("auth.es_soporte", "Esa es la cuenta del panel de control. Entra en /control.", 401);
            throw invalid;
        }
        if (!user.IsActive || user.PasswordHash is null) throw invalid;
        // Los intentos fallidos se guardan en el local de la persona
        tenants.Use(db.TenantOf(user));
        Rule.Ensure(!user.IsLocked(now), "auth.bloqueada", "Demasiados intentos. Prueba de nuevo en 15 minutos.");
        if (!hasher.Verify(user.PasswordHash, input.Password))
        {
            user.LoginFailed(now);
            await db.SaveChangesAsync(ct);
            throw invalid;
        }
        // Recién con la contraseña correcta se dice si el local está suspendido
        await EnterTenantAsync(user, ct);

        if (user.RequiresMfa && app.AdminLoginCode != false && !await IsTrustedAsync(user.Id, PrincipalType.User, input.DeviceToken, ct))
        {
            var challenge = await SendOtpAsync(user.Id, PrincipalType.User, user.Email, user.FullName, ct);
            await db.SaveChangesAsync(ct);
            return new AuthResult(true, challenge, null, null, null, null, null);
        }

        user.LoginSucceeded(now);
        var result = await IssueAsync(user.Id, PrincipalType.User, user.FullName, user.Email, user.Role, user.SecurityStamp, ip, userAgent, null, ct);
        db.Log(new SystemUser(new Actor(user.Id, user.FullName)), now, "Usuarios", "login", nameof(User), user.Id.ToString(), user.Email, "Inició sesión.");
        await db.SaveChangesAsync(ct);
        return result;
    }, ct);

    public Task<AuthResult> VerifyOtpAsync(OtpInput input, string? ip, string? userAgent, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        var now = clock.Now;
        var otp = await db.LoginOtps.FirstOrDefaultAsync(o => o.Id == input.ChallengeId, ct);
        var invalid = new BusinessRuleException("auth.codigo", "El código no es válido o ya venció.", 401);
        if (otp is null || !otp.IsUsable(now)) throw invalid;
        if (otp.CodeHash != tokens.Hash(input.Code.Trim()))
        {
            otp.Fail();
            await db.SaveChangesAsync(ct);
            throw invalid;
        }
        otp.Use(now);
        string? device = null;
        if (input.TrustDevice)
        {
            device = tokens.NewOpaqueToken();
            db.TrustedDevices.Add(new TrustedDevice(otp.PrincipalId, otp.PrincipalType, tokens.Hash(device), now, userAgent));
        }

        AuthResult result;
        if (otp.PrincipalType == PrincipalType.User)
        {
            var user = await db.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == otp.PrincipalId, ct);
            Rule.Ensure(user.IsActive, "auth.inactiva", "La cuenta está desactivada.");
            await EnterTenantAsync(user, ct);
            user.LoginSucceeded(now);
            result = await IssueAsync(user.Id, PrincipalType.User, user.FullName, user.Email, user.Role, user.SecurityStamp, ip, userAgent, device, ct);
        }
        else
        {
            var s = await db.SupportAccounts.FirstAsync(x => x.Id == otp.PrincipalId, ct);
            s.LoginSucceeded(now);
            result = await IssueAsync(s.Id, PrincipalType.Support, SupportName, s.Email, null, s.SecurityStamp, ip, userAgent, device, ct);
        }
        await db.SaveChangesAsync(ct);
        return result;
    }, ct);

    /// <summary>Refresh rotativo: el token usado se revoca y se entrega uno nuevo.</summary>
    public async Task<AuthResult> RefreshAsync(string refreshToken, string? ip, string? userAgent, CancellationToken ct) =>
        // null = posible robo: el cierre de sesiones ya quedó guardado y recién ahí se rechaza (un throw adentro lo desharía)
        await RotateAsync(refreshToken, ip, userAgent, ct) ?? throw new BusinessRuleException("auth.sesion", "La sesión venció. Vuelve a entrar.", 401);

    private Task<AuthResult?> RotateAsync(string refreshToken, string? ip, string? userAgent, CancellationToken ct) => uow.InTransactionAsync<AuthResult?>(async () =>
    {
        var now = clock.Now;
        var hash = tokens.Hash(refreshToken);
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.RefreshHash == hash, ct);
        var invalid = new BusinessRuleException("auth.sesion", "La sesión venció. Vuelve a entrar.", 401);
        if (session is null) throw invalid;
        // Mismo refresh casi a la vez (dos pestañas, recargar a media renovación): sesión hermana
        var concurrent = !session.IsActive(now) && session.InRotationGrace(now);
        if (!session.IsActive(now) && !concurrent)
        {
            // Un refresh ya cambiado que vuelve a aparecer fuera del margen: posible robo. Se cierran todas sus sesiones.
            if (session.RotatedAt is not null)
                await db.Sessions.Where(s => s.PrincipalId == session.PrincipalId && s.RevokedAt == null).ForEachAsync(s => s.Revoke(now), ct);
            await db.SaveChangesAsync(ct);
            return null;
        }
        session.Rotate(now);
        AuthResult result;
        if (session.PrincipalType == PrincipalType.User)
        {
            var u = await db.Users.IgnoreQueryFilters().FirstAsync(x => x.Id == session.PrincipalId, ct);
            if (!u.IsActive) throw invalid;
            await EnterTenantAsync(u, ct);
            result = await IssueAsync(u.Id, PrincipalType.User, u.FullName, u.Email, u.Role, u.SecurityStamp, ip, userAgent, null, ct);
        }
        else
        {
            var s = await db.SupportAccounts.FirstAsync(x => x.Id == session.PrincipalId, ct);
            if (!s.IsActive) throw invalid;
            result = await IssueAsync(s.Id, PrincipalType.Support, SupportName, s.Email, null, s.SecurityStamp, ip, userAgent, null, ct);
        }
        await db.SaveChangesAsync(ct);
        return result;
    }, ct);

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) return;
        var hash = tokens.Hash(refreshToken);
        var s = await db.Sessions.FirstOrDefaultAsync(x => x.RefreshHash == hash, ct);
        s?.Revoke(clock.Now);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Cierra todas las sesiones de la persona (cambia su sello de seguridad).</summary>
    public Task LogoutEverywhereAsync(CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        var u = await CurrentUserEntityAsync(ct);
        u.RotateStamp();
        await db.Sessions.Where(s => s.PrincipalId == u.Id && s.RevokedAt == null).ForEachAsync(s => s.Revoke(clock.Now), ct);
        await db.SaveChangesAsync(ct);
    }, ct);

    public MeDto Me()
    {
        if (me.IsSupport) return new MeDto(me.Actor.Id!.Value, me.Actor.Name, null, null, "Soporte", null, true, []);
        var role = me.Role ?? throw new BusinessRuleException("auth.sesion", "Sin sesión.", 401);
        return new MeDto(me.UserId!.Value, me.Actor.Name, null, role, RolePermissions.Label(role), null, false, [.. RolePermissions.Of(role)]);
    }

    public async Task<MeDto> MeAsync(CancellationToken ct)
    {
        if (me.IsSupport) return Me();
        var u = await CurrentUserEntityAsync(ct);
        return ToMe(u) with { Local = await LocalNameAsync(ct) };
    }

    private async Task<string?> LocalNameAsync(CancellationToken ct) =>
        tenants.TenantId is { } t ? await db.Tenants.AsNoTracking().Where(x => x.Id == t).Select(x => x.Name).FirstOrDefaultAsync(ct) : null;

    // ---- Contraseñas --------------------------------------------------------------------------

    public Task ChangePasswordAsync(ChangePasswordInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        var u = await CurrentUserEntityAsync(ct);
        Rule.Ensure(u.PasswordHash is not null && hasher.Verify(u.PasswordHash, input.Current), "auth.clave_actual", "La contraseña actual no es correcta.");
        ValidatePassword(input.Password);
        u.SetPassword(hasher.Hash(input.Password));
        db.Log(me, clock.Now, "Usuarios", "clave", nameof(User), u.Id.ToString(), u.Email, "Cambió su contraseña.");
        await db.SaveChangesAsync(ct);
    }, ct);

    /// <summary>Crea o restablece la contraseña con el enlace del correo (un solo uso, 72 h para cuentas nuevas, 1 h para restablecer).</summary>
    public Task SetPasswordAsync(SetPasswordInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        var now = clock.Now;
        var hash = tokens.Hash(input.Token);
        var reset = await db.PasswordResets.FirstOrDefaultAsync(r => r.TokenHash == hash, ct);
        Rule.Ensure(reset is not null && reset.IsUsable(now), "auth.enlace", "El enlace no es válido o ya venció. Pide uno nuevo a un Administrador.");
        ValidatePassword(input.Password);
        var u = await db.Users.IgnoreQueryFilters().FirstAsync(x => x.Id == reset!.UserId, ct);
        await EnterTenantAsync(u, ct);
        u.SetPassword(hasher.Hash(input.Password));
        reset!.Use(now);
        await db.Sessions.Where(s => s.PrincipalId == u.Id && s.RevokedAt == null).ForEachAsync(s => s.Revoke(now), ct);
        db.Log(new SystemUser(new Actor(u.Id, u.FullName)), now, "Usuarios", "clave", nameof(User), u.Id.ToString(), u.Email, "Creó su contraseña con el enlace del correo.");
        await db.SaveChangesAsync(ct);
    }, ct);

    public static void ValidatePassword(string password)
    {
        Rule.Ensure(password.Length >= MinPasswordLength, "auth.clave_corta", $"La contraseña necesita al menos {MinPasswordLength} caracteres.");
        Rule.Ensure(!CommonPasswords.Contains(password.ToLowerInvariant()), "auth.clave_comun", "Esa contraseña es muy común. Elige otra.");
    }

    private static readonly HashSet<string> CommonPasswords =
        ["1234567890", "0123456789", "contraseña", "contrasena1", "password123", "qwertyuiop", "autorepuestos", "diogenes123", "panama2026", "1111111111"];

    // ---- Usuarios (Administrador o Soporte) ---------------------------------------------------

    public async Task<List<UserDto>> UsersAsync(CancellationToken ct)
    {
        await EnsureCanManageAsync(ct);
        var users = await db.Users.AsNoTracking().OrderBy(u => !u.IsActive).ThenBy(u => u.Role).ThenBy(u => u.FullName).ToListAsync(ct);
        return [.. users.Select(ToDto)];
    }

    public Task<UserDto> CreateUserAsync(UserInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        await EnsureCanManageAsync(ct);
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.FullName), "usuario.nombre", "Escribe el nombre.");
        Rule.Ensure(input.Email.Contains('@'), "usuario.correo", "Escribe un correo válido.");
        var mail = input.Email.Trim().ToLowerInvariant();
        Rule.Ensure(!await EmailTakenAsync(mail, null, ct), "usuario.duplicado", "Ya hay una cuenta con ese correo.");
        var u = new User(input.FullName, mail, input.Role, input.Phone, input.Title, clock.Now);
        db.Users.Add(u);
        await SendPasswordLinkAsync(u, TimeSpan.FromHours(72), welcome: true, ct);
        db.Log(me, clock.Now, "Usuarios", "alta", nameof(User), u.Id.ToString(), u.Email,
            $"Creó la cuenta de {u.FullName} como {RolePermissions.Label(u.Role)}. Le llegó un enlace al correo para crear su contraseña.");
        await db.SaveChangesAsync(ct);
        return ToDto(u);
    }, ct);

    public Task<UserDto> UpdateUserAsync(Guid id, UserPatch patch, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        await EnsureCanManageAsync(ct);
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("usuario", "No existe esa cuenta.");
        var now = clock.Now;
        if (patch.Email is { } mail && mail.Trim().ToLowerInvariant() != u.Email)
            Rule.Ensure(!await EmailTakenAsync(mail, id, ct), "usuario.duplicado", "Ya hay una cuenta con ese correo.");
        u.UpdateProfile(patch.FullName ?? u.FullName, patch.Phone ?? u.Phone, patch.Title ?? u.Title, patch.Email ?? u.Email);
        if (patch.AutoclientWorkerId is not null) u.LinkWorker(patch.AutoclientWorkerId == "" ? null : patch.AutoclientWorkerId);

        // Siempre queda al menos un Administrador activo
        var losesAdmin = u.Role == Role.Admin && u.IsActive && ((patch.Role is { } r && r != Role.Admin) || patch.Active == false);
        if (losesAdmin)
            Rule.Ensure(await db.Users.CountAsync(x => x.Role == Role.Admin && x.IsActive && x.Id != id, ct) > 0, "usuario.ultimo_admin",
                "Tiene que quedar al menos un Administrador activo.");

        if (patch.Role is { } role && role != u.Role)
        {
            var from = u.Role;
            u.ChangeRole(role);
            db.Log(me, now, "Usuarios", "rol", nameof(User), u.Id.ToString(), u.Email, $"Cambió el rol de {u.FullName} de {RolePermissions.Label(from)} a {RolePermissions.Label(role)}.");
        }
        if (patch.Active is { } active && active != u.IsActive)
        {
            u.SetActive(active);
            if (!active) await db.Sessions.Where(s => s.PrincipalId == u.Id && s.RevokedAt == null).ForEachAsync(s => s.Revoke(now), ct);
            db.Log(me, now, "Usuarios", active ? "activo" : "inactivo", nameof(User), u.Id.ToString(), u.Email,
                active ? $"Activó la cuenta de {u.FullName}." : $"Desactivó la cuenta de {u.FullName}: ya no puede entrar, su historial se conserva.");
        }
        await db.SaveChangesAsync(ct);
        return ToDto(u);
    }, ct);

    /// <summary>Restablecer: la persona recibe un enlace (1 hora) para crear una contraseña nueva. Nadie la ve.</summary>
    public Task ResetPasswordAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        await EnsureCanManageAsync(ct);
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("usuario", "No existe esa cuenta.");
        Rule.Ensure(u.IsActive, "usuario.inactivo", "La cuenta está desactivada.");
        await SendPasswordLinkAsync(u, TimeSpan.FromHours(1), welcome: false, ct);
        db.Log(me, clock.Now, "Usuarios", "clave", nameof(User), u.Id.ToString(), u.Email, $"Le envió a {u.Email} un enlace para crear una contraseña nueva.");
        await db.SaveChangesAsync(ct);
    }, ct);

    public async Task<List<AccessLogDto>> AccessLogAsync(int take, CancellationToken ct)
    {
        await EnsureCanManageAsync(ct);
        return await db.AuditEntries.AsNoTracking().Where(a => a.Area == "Usuarios" && a.Action != "login").OrderByDescending(a => a.Id).Take(Math.Clamp(take, 1, 200))
            .Select(a => new AccessLogDto(a.Id, a.At, a.ActorName, a.Action, a.EntityRef, a.Detail)).ToListAsync(ct);
    }

    // ---- Soporte (desarrollador) ----------------------------------------------------------

    public const string SupportName = "Soporte (desarrollador)";

    /// <summary>Superadmin (desarrollador): administra los autorepuestos desde /control. No pertenece a ningún local.</summary>
    public Task<AuthResult> SupportLoginAsync(LoginInput input, string? ip, string? userAgent, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        var mail = input.Email.Trim().ToLowerInvariant();
        var s = await db.SupportAccounts.FirstOrDefaultAsync(x => x.Email == mail && x.IsActive, ct);
        if (s is null || !hasher.Verify(s.PasswordHash, input.Password))
            throw new BusinessRuleException("auth.invalido", "Correo o contraseña incorrectos.", 401);
        // Código por correo igual que el Administrador: se activa cuando haya correo configurado
        if (app.AdminLoginCode != false && !await IsTrustedAsync(s.Id, PrincipalType.Support, input.DeviceToken, ct))
        {
            var challenge = await SendOtpAsync(s.Id, PrincipalType.Support, s.Email, s.Name, ct);
            await db.SaveChangesAsync(ct);
            return new AuthResult(true, challenge, null, null, null, null, null);
        }
        s.LoginSucceeded(clock.Now);
        var result = await IssueAsync(s.Id, PrincipalType.Support, SupportName, s.Email, null, s.SecurityStamp, ip, userAgent, null, ct);
        await db.SaveChangesAsync(ct);
        return result;
    }, ct);

    /// <summary>Crea la cuenta de Soporte al arrancar si no existe (variables SUPPORT_EMAIL y SUPPORT_PASSWORD).</summary>
    public async Task EnsureSupportAccountAsync(string? emailAddress, string? password, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(emailAddress) || string.IsNullOrWhiteSpace(password)) return;
        var mail = emailAddress.Trim().ToLowerInvariant();
        if (await db.SupportAccounts.AnyAsync(s => s.Email == mail, ct)) return;
        db.SupportAccounts.Add(new SupportAccount(mail, SupportName, hasher.Hash(password)));
        await db.SaveChangesAsync(ct);
    }

    // ---- Apoyo ------------------------------------------------------------------------------

    private async Task EnsureCanManageAsync(CancellationToken ct)
    {
        if (me.IsSupport)
        {
            var b = await db.Business.AsNoTracking().SingleAsync(ct);
            Rule.Ensure(b.SupportAccessEnabled, "soporte.revocado", "El negocio quitó el acceso de Soporte.");
            return;
        }
        Guard.Require(me, Permission.Usuarios);
    }

    /// <summary>Desde aquí la petición trabaja en el local de la persona (si está activo).</summary>
    private async Task EnterTenantAsync(User u, CancellationToken ct)
    {
        var id = db.TenantOf(u);
        var t = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        Rule.Ensure(t is { Status: Domain.Platform.TenantStatus.Activo }, "local.suspendido", "Este autorepuesto está suspendido. Comunícate con soporte.");
        tenants.Use(id);
    }

    public Task<bool> EmailTakenAsync(string mail, Guid? except, CancellationToken ct)
    {
        var m = mail.Trim().ToLowerInvariant();
        return db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == m && u.Id != except, ct);
    }

    private async Task<User> CurrentUserEntityAsync(CancellationToken ct) =>
        me.UserId is { } id ? await db.Users.FirstAsync(u => u.Id == id, ct) : throw new BusinessRuleException("auth.sesion", "Sin sesión de usuario.", 401);

    private async Task<bool> IsTrustedAsync(Guid principal, PrincipalType type, string? deviceToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(deviceToken)) return false;
        var hash = tokens.Hash(deviceToken);
        var now = clock.Now;
        return await db.TrustedDevices.AnyAsync(d => d.PrincipalId == principal && d.PrincipalType == type && d.TokenHash == hash && d.ExpiresAt > now, ct);
    }

    private async Task<Guid> SendOtpAsync(Guid principal, PrincipalType type, string to, string name, CancellationToken ct)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000");
        var otp = new LoginOtp(principal, type, tokens.Hash(code), clock.Now);
        db.LoginOtps.Add(otp);
        await email.SendAsync(to, $"Tu código de Auto Stock: {code}",
            $"<p>Hola {WebUtility.HtmlEncode(name)}:</p><p>Tu código para entrar es <b style=\"font-size:20px\">{code}</b>. Vence en 10 minutos.</p><p>Si no fuiste tú, avisa a un Administrador.</p>", ct);
        return otp.Id;
    }

    private async Task SendPasswordLinkAsync(User u, TimeSpan life, bool welcome, CancellationToken ct)
    {
        var token = tokens.NewOpaqueToken();
        db.PasswordResets.Add(new PasswordReset(u.Id, tokens.Hash(token), clock.Now, life, me.Actor));
        var link = $"{app.PublicBaseUrl.TrimEnd('/')}/clave?token={Uri.EscapeDataString(token)}";
        var subject = welcome ? "Tu cuenta de Auto Stock" : "Crea una contraseña nueva para Auto Stock";
        var body = welcome
            ? $"<p>Hola {WebUtility.HtmlEncode(u.FullName)}:</p><p>Te crearon una cuenta como <b>{RolePermissions.Label(u.Role)}</b>. Crea tu contraseña aquí (vence en 72 horas):</p><p><a href=\"{link}\">{link}</a></p>"
            : $"<p>Hola {WebUtility.HtmlEncode(u.FullName)}:</p><p>Crea una contraseña nueva aquí (vence en 1 hora):</p><p><a href=\"{link}\">{link}</a></p><p>Si no lo pediste, avisa a un Administrador.</p>";
        await email.SendAsync(u.Email, subject, body, ct);
    }

    private async Task<AuthResult> IssueAsync(Guid principal, PrincipalType type, string name, string? mail, Role? role, string stamp, string? ip, string? userAgent,
        string? deviceToken, CancellationToken ct)
    {
        var refresh = tokens.NewOpaqueToken();
        db.Sessions.Add(new Session(principal, type, tokens.Hash(refresh), clock.Now, tokens.RefreshLifetime, ip, userAgent));
        var tenant = type == PrincipalType.User ? tenants.TenantId : null;
        var access = tokens.CreateAccessToken(principal, type, name, mail, role, stamp, tenant);
        MeDto meDto = type == PrincipalType.Support
            ? new MeDto(principal, name, mail, null, "Soporte", null, true, [])
            : ToMe(await db.Users.FirstAsync(u => u.Id == principal, ct)) with { Local = await LocalNameAsync(ct) };
        return new AuthResult(false, null, access, clock.Now.Add(tokens.AccessLifetime), refresh, deviceToken, meDto);
    }

    private static MeDto ToMe(User u) => new(u.Id, u.FullName, u.Email, u.Role, RolePermissions.Label(u.Role), u.Title, false, [.. RolePermissions.Of(u.Role)]);

    public static UserDto ToDto(User u) => new(u.Id, u.FullName, u.Email, u.Phone, u.Role, RolePermissions.Label(u.Role), u.Title, u.IsActive, u.PasswordHash is not null,
        u.LastLoginAt, u.CreatedAt, u.AutoclientWorkerId);

    /// <summary>Actor fijo para registrar acciones antes de que exista la sesión (inicio de sesión, enlace de clave).</summary>
    private sealed class SystemUser(Actor actor) : ICurrentUser
    {
        public Actor Actor => actor;
        public Guid? UserId => actor.Id;
        public Role? Role => null;
        public bool IsSupport => false;
        public bool Can(Permission permission) => false;
        public string? Ip => null;
    }
}
