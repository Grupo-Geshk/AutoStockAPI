using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Identity;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Platform;

public sealed record TenantDto(Guid Id, string Name, TenantStatus Status, DateTimeOffset CreatedAt, string? Notes, bool IsDefault,
    int Users, int ActiveUsers, int Products, int Sales, DateTimeOffset? LastActivity, string? AdminEmail);
public sealed record TenantInput(string Name, string AdminName, string AdminEmail, string AdminPassword, string? Notes);
public sealed record TenantPatch(string? Name, TenantStatus? Status, string? Notes);
public sealed record PlatformUserInput(string FullName, string Email, Role Role, string Password, string? Phone, string? Title);
public sealed record PlatformUserPatch(string? FullName, string? Email, Role? Role, bool? Active, string? Password, string? Phone, string? Title);

/// <summary>
/// Panel de control del superadmin (/control): da de alta autorepuestos, crea sus usuarios con la
/// contraseña que él elige, cambia roles y contraseñas y suspende locales. Trabaja local por local
/// fijando el tenant; las acciones quedan en el historial de cada local como "Soporte".
/// </summary>
public sealed class PlatformService(IAppDbContext db, IUnitOfWork uow, IPasswordHasher hasher, ICurrentUser me, IClock clock,
    ITenantContext tenants, ITenantSeeder seeder, IdentityService identity)
{
    private void EnsureSuperadmin()
    {
        if (!me.IsSupport) throw new BusinessRuleException("plataforma.permiso", "Solo el superadmin puede usar el panel de control.", 403);
    }

    // ---- Autorepuestos ------------------------------------------------------------------------

    public async Task<List<TenantDto>> ListAsync(CancellationToken ct)
    {
        EnsureSuperadmin();
        var list = await db.Tenants.AsNoTracking().OrderBy(t => t.CreatedAt).ToListAsync(ct);
        var users = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(u => EF.Property<Guid>(u, "TenantId"))
            .Select(g => new { g.Key, All = g.Count(), Active = g.Count(u => u.IsActive) }).ToDictionaryAsync(x => x.Key, ct);
        var products = await db.Products.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(p => EF.Property<Guid>(p, "TenantId")).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var sales = await db.Sales.IgnoreQueryFilters().AsNoTracking().Where(s => s.SaleNumber != null)
            .GroupBy(s => EF.Property<Guid>(s, "TenantId")).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var activity = await db.AuditEntries.IgnoreQueryFilters().AsNoTracking().Where(a => EF.Property<Guid?>(a, "TenantId") != null)
            .GroupBy(a => EF.Property<Guid?>(a, "TenantId")).Select(g => new { g.Key, At = g.Max(a => a.At) }).ToDictionaryAsync(x => x.Key!.Value, x => x.At, ct);
        var admins = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.Role == Role.Admin)
            .OrderBy(u => u.CreatedAt).Select(u => new { T = EF.Property<Guid>(u, "TenantId"), u.Email }).ToListAsync(ct);

        return [.. list.Select(t => new TenantDto(t.Id, t.Name, t.Status, t.CreatedAt, t.Notes, t.Id == Tenant.DefaultId,
            users.GetValueOrDefault(t.Id)?.All ?? 0, users.GetValueOrDefault(t.Id)?.Active ?? 0,
            products.GetValueOrDefault(t.Id), sales.GetValueOrDefault(t.Id), activity.TryGetValue(t.Id, out var at) ? at : null,
            admins.FirstOrDefault(a => a.T == t.Id)?.Email))];
    }

    /// <summary>Alta de un autorepuesto con su Administrador (correo y contraseña que pone el superadmin).</summary>
    public async Task<TenantDto> CreateAsync(TenantInput input, CancellationToken ct)
    {
        EnsureSuperadmin();
        var id = await uow.InTransactionAsync(async () =>
        {
            var mail = CheckEmail(input.AdminEmail);
            Rule.Ensure(!string.IsNullOrWhiteSpace(input.AdminName), "usuario.nombre", "Escribe el nombre del Administrador.");
            Rule.Ensure(!await identity.EmailTakenAsync(mail, null, ct), "usuario.duplicado", "Ya hay una cuenta con ese correo.");
            IdentityService.ValidatePassword(input.AdminPassword);
            Rule.Ensure(!await db.Tenants.AnyAsync(t => t.Name.ToLower() == input.Name.Trim().ToLower(), ct), "local.duplicado", "Ya hay un autorepuesto con ese nombre.");

            var now = clock.Now;
            var tenant = new Tenant(input.Name, now);
            tenant.SetNotes(input.Notes);
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync(ct);

            // Desde aquí todo se guarda en el local nuevo
            tenants.Use(tenant.Id);
            await seeder.SeedTenantAsync(ct);
            var business = await db.Business.SingleAsync(ct);
            business.TradeName = tenant.Name;

            var admin = new User(input.AdminName, mail, Role.Admin, null, null, now);
            admin.SetPassword(hasher.Hash(input.AdminPassword));
            db.Users.Add(admin);
            db.Log(me, now, "Usuarios", "alta", nameof(User), admin.Id.ToString(), admin.Email,
                $"Soporte dio de alta el autorepuesto {tenant.Name} con {admin.FullName} como Administrador.");
            await db.SaveChangesAsync(ct);
            return tenant.Id;
        }, ct);
        return (await ListAsync(ct)).First(t => t.Id == id);
    }

    public async Task<TenantDto> UpdateAsync(Guid id, TenantPatch patch, CancellationToken ct)
    {
        EnsureSuperadmin();
        await uow.InTransactionAsync(async () =>
        {
            var t = await db.Tenants.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("local", "No existe ese autorepuesto.");
            tenants.Use(t.Id);
            var now = clock.Now;
            if (patch.Name is { } name && name.Trim() != t.Name)
            {
                Rule.Ensure(!await db.Tenants.AnyAsync(x => x.Id != id && x.Name.ToLower() == name.Trim().ToLower(), ct), "local.duplicado", "Ya hay un autorepuesto con ese nombre.");
                t.Rename(name);
            }
            if (patch.Notes is not null) t.SetNotes(patch.Notes);
            if (patch.Status is { } status && status != t.Status)
            {
                t.SetStatus(status);
                // Suspender cierra las sesiones abiertas de ese local
                if (status == TenantStatus.Suspendido)
                {
                    var ids = await db.Users.Select(u => u.Id).ToListAsync(ct);
                    await db.Sessions.Where(s => ids.Contains(s.PrincipalId) && s.RevokedAt == null).ForEachAsync(s => s.Revoke(now), ct);
                }
                db.Log(me, now, "Usuarios", status == TenantStatus.Activo ? "activo" : "inactivo", nameof(Tenant), t.Id.ToString(), t.Name,
                    status == TenantStatus.Activo ? "Soporte reactivó el autorepuesto." : "Soporte suspendió el autorepuesto: nadie del local puede entrar; los datos se conservan.");
            }
            await db.SaveChangesAsync(ct);
        }, ct);
        return (await ListAsync(ct)).First(t => t.Id == id);
    }

    // ---- Usuarios de un autorepuesto ---------------------------------------------------------

    public async Task<List<UserDto>> UsersAsync(Guid tenantId, CancellationToken ct)
    {
        await EnterAsync(tenantId, ct);
        var users = await db.Users.AsNoTracking().OrderBy(u => !u.IsActive).ThenBy(u => u.Role).ThenBy(u => u.FullName).ToListAsync(ct);
        return [.. users.Select(IdentityService.ToDto)];
    }

    public Task<UserDto> CreateUserAsync(Guid tenantId, PlatformUserInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        await EnterAsync(tenantId, ct);
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.FullName), "usuario.nombre", "Escribe el nombre.");
        var mail = CheckEmail(input.Email);
        Rule.Ensure(!await identity.EmailTakenAsync(mail, null, ct), "usuario.duplicado", "Ya hay una cuenta con ese correo.");
        IdentityService.ValidatePassword(input.Password);
        var u = new User(input.FullName, mail, input.Role, input.Phone, input.Title, clock.Now);
        u.SetPassword(hasher.Hash(input.Password));
        db.Users.Add(u);
        db.Log(me, clock.Now, "Usuarios", "alta", nameof(User), u.Id.ToString(), u.Email,
            $"Soporte creó la cuenta de {u.FullName} como {RolePermissions.Label(u.Role)}, con contraseña asignada.");
        await db.SaveChangesAsync(ct);
        return IdentityService.ToDto(u);
    }, ct);

    public Task<UserDto> UpdateUserAsync(Guid tenantId, Guid userId, PlatformUserPatch patch, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        await EnterAsync(tenantId, ct);
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct) ?? throw Rule.NotFound("usuario", "No existe esa cuenta en este autorepuesto.");
        var now = clock.Now;
        if (patch.Email is { } email && email.Trim().ToLowerInvariant() != u.Email)
            Rule.Ensure(!await identity.EmailTakenAsync(CheckEmail(email), u.Id, ct), "usuario.duplicado", "Ya hay una cuenta con ese correo.");
        static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        var before = $"{u.FullName} ({u.Email})";
        if (patch.FullName is not null) Rule.Ensure(!string.IsNullOrWhiteSpace(patch.FullName), "usuario.nombre", "Escribe el nombre.");
        u.UpdateProfile(patch.FullName ?? u.FullName, patch.Phone is null ? u.Phone : Clean(patch.Phone), patch.Title is null ? u.Title : Clean(patch.Title), patch.Email ?? u.Email);
        if (before != $"{u.FullName} ({u.Email})")
            db.Log(me, now, "Usuarios", "editar", nameof(User), u.Id.ToString(), u.Email, $"Soporte cambió los datos de {before} a {u.FullName} ({u.Email}).");

        var losesAdmin = u.Role == Role.Admin && u.IsActive && ((patch.Role is { } r && r != Role.Admin) || patch.Active == false);
        if (losesAdmin)
            Rule.Ensure(await db.Users.CountAsync(x => x.Role == Role.Admin && x.IsActive && x.Id != u.Id, ct) > 0, "usuario.ultimo_admin",
                "Tiene que quedar al menos un Administrador activo en el autorepuesto.");
        if (patch.Role is { } role && role != u.Role)
        {
            var from = u.Role;
            u.ChangeRole(role);
            db.Log(me, now, "Usuarios", "rol", nameof(User), u.Id.ToString(), u.Email, $"Soporte cambió el rol de {u.FullName} de {RolePermissions.Label(from)} a {RolePermissions.Label(role)}.");
        }
        if (patch.Active is { } active && active != u.IsActive)
        {
            u.SetActive(active);
            db.Log(me, now, "Usuarios", active ? "activo" : "inactivo", nameof(User), u.Id.ToString(), u.Email,
                active ? $"Soporte activó la cuenta de {u.FullName}." : $"Soporte desactivó la cuenta de {u.FullName}.");
        }
        if (!string.IsNullOrEmpty(patch.Password))
        {
            IdentityService.ValidatePassword(patch.Password);
            u.SetPassword(hasher.Hash(patch.Password));
            db.Log(me, now, "Usuarios", "clave", nameof(User), u.Id.ToString(), u.Email, $"Soporte le asignó una contraseña nueva a {u.FullName}.");
        }
        // Contraseña nueva o cuenta desactivada: se cierran sus sesiones
        if (!string.IsNullOrEmpty(patch.Password) || patch.Active == false)
            await db.Sessions.Where(s => s.PrincipalId == u.Id && s.RevokedAt == null).ForEachAsync(s => s.Revoke(now), ct);
        await db.SaveChangesAsync(ct);
        return IdentityService.ToDto(u);
    }, ct);

    public Task DeleteUserAsync(Guid tenantId, Guid userId, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        await EnterAsync(tenantId, ct);
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct) ?? throw Rule.NotFound("usuario", "No existe esa cuenta en este autorepuesto.");
        if (u.Role == Role.Admin && u.IsActive)
            Rule.Ensure(await db.Users.CountAsync(x => x.Role == Role.Admin && x.IsActive && x.Id != u.Id, ct) > 0, "usuario.ultimo_admin",
                "Tiene que quedar al menos un Administrador activo en el autorepuesto.");
        // Sus registros (ventas, historial…) guardan el nombre, así que se pueden borrar sus accesos y la cuenta
        await db.Sessions.Where(x => x.PrincipalId == u.Id).ExecuteDeleteAsync(ct);
        await db.LoginOtps.Where(x => x.PrincipalId == u.Id).ExecuteDeleteAsync(ct);
        await db.TrustedDevices.Where(x => x.PrincipalId == u.Id).ExecuteDeleteAsync(ct);
        await db.PasswordResets.Where(x => x.UserId == u.Id).ExecuteDeleteAsync(ct);
        db.Users.Remove(u);
        db.Log(me, clock.Now, "Usuarios", "baja", nameof(User), u.Id.ToString(), u.Email, $"Soporte eliminó la cuenta de {u.FullName} ({u.Email}).");
        await db.SaveChangesAsync(ct);
        return true;
    }, ct);

    private async Task EnterAsync(Guid tenantId, CancellationToken ct)
    {
        EnsureSuperadmin();
        Rule.Ensure(await db.Tenants.AnyAsync(t => t.Id == tenantId, ct), "local", "No existe ese autorepuesto.");
        tenants.Use(tenantId);
    }

    private static string CheckEmail(string email)
    {
        var mail = (email ?? "").Trim().ToLowerInvariant();
        Rule.Ensure(mail.Length > 3 && mail.Contains('@') && mail.IndexOf('@') < mail.Length - 1, "usuario.correo", "Escribe un correo válido.");
        return mail;
    }
}
