using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using AutoStock.Application.Abstractions;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Infrastructure.Persistence;
using AutoStock.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AutoStock.Api.Security;

/// <summary>Quién hace la petición, leído del token (personas) o de la clave de AutoClient.</summary>
public sealed class CurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    private ClaimsPrincipal? P => http.HttpContext?.User;
    private bool Authenticated => P?.Identity?.IsAuthenticated == true;

    public bool IsSupport => P?.FindFirstValue(Claims.PrincipalType) == "support";
    public bool IsAutoClient => P?.FindFirstValue(Claims.PrincipalType) == "autoclient";

    public Guid? UserId => Authenticated && !IsAutoClient && Guid.TryParse(P!.FindFirstValue("sub") ?? P!.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public Role? Role => Enum.TryParse<Role>(P?.FindFirstValue(Claims.Role), ignoreCase: true, out var r) && !IsSupport && !IsAutoClient ? r : null;

    public Actor Actor =>
        !Authenticated ? Actor.System
        : IsAutoClient ? Actor.Taller
        : new Actor(UserId, P!.FindFirstValue("name") ?? P!.FindFirstValue(ClaimTypes.Name) ?? "?", IsSupport ? ActorType.Support : ActorType.User);

    /// <summary>
    /// Soporte administra cuentas y configuración, pero no ve costos ni aprueba (esa es decisión del
    /// negocio). AutoClient solo consulta el catálogo y pide piezas.
    /// </summary>
    public bool Can(Permission permission)
    {
        if (IsAutoClient) return permission is Permission.Catalogo or Permission.PedirPieza;
        if (IsSupport) return permission is Permission.Usuarios or Permission.Catalogo;
        return Role is { } r && RolePermissions.Has(r, permission);
    }

    public string? Ip => http.HttpContext?.Connection.RemoteIpAddress?.ToString();
}

/// <summary>
/// Local de la petición: el del token de la persona (AutoClient trabaja con el local principal). Los
/// enlaces públicos, el inicio de sesión, las tareas y el panel de control lo fijan con Use.
/// </summary>
public sealed class TenantContext(IHttpContextAccessor http) : ITenantContext
{
    private Guid? chosen;

    public Guid? TenantId => chosen ?? FromPrincipal(http.HttpContext?.User);

    public void Use(Guid tenantId) => chosen = tenantId;

    public static Guid? FromPrincipal(ClaimsPrincipal? p) =>
        p?.FindFirstValue(Claims.PrincipalType) == "autoclient" ? AutoStock.Domain.Platform.Tenant.DefaultId
        : Guid.TryParse(p?.FindFirstValue(Claims.Tenant), out var t) ? t : null;
}

/// <summary>
/// Cuando cambia el rol, se desactiva la cuenta o se cierra sesión en todos lados, el sello de
/// seguridad cambia y los tokens viejos dejan de servir (se revisa con caché de 30 s).
/// </summary>
public static class StampValidation
{
    public static async Task ValidateAsync(TokenValidatedContext ctx)
    {
        var p = ctx.Principal!;
        if (!Guid.TryParse(p.FindFirstValue("sub") ?? p.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) { ctx.Fail("sin sujeto"); return; }
        var stamp = p.FindFirstValue(Claims.Stamp);
        var support = p.FindFirstValue(Claims.PrincipalType) == "support";
        var cache = ctx.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
        var current = await cache.GetOrCreateAsync($"stamp:{id}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
            var db = ctx.HttpContext.RequestServices.GetRequiredService<AutoStockDbContext>();
            if (support)
                return await db.SupportAccounts.AsNoTracking().Where(s => s.Id == id && s.IsActive).Select(s => s.SecurityStamp).FirstOrDefaultAsync();
            // La persona sigue activa, en el local del token, y ese local no está suspendido
            var tenant = TenantContext.FromPrincipal(p);
            return await db.Users.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.Id == id && u.IsActive && EF.Property<Guid>(u, AutoStockDbContext.TenantColumn) == tenant
                    && db.Tenants.Any(t => t.Id == tenant && t.Status == AutoStock.Domain.Platform.TenantStatus.Activo))
                .Select(u => u.SecurityStamp).FirstOrDefaultAsync();
        });
        if (current is null || current != stamp) ctx.Fail("sesión revocada");
    }
}

/// <summary>AutoClient llama con la cabecera X-Api-Key (comparación en tiempo constante).</summary>
public sealed class ApiKeyHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    IOptions<AutoClientOptions> autoclient) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AutoClientKey";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var expected = autoclient.Value.InboundKey;
        if (string.IsNullOrWhiteSpace(expected) || !Request.Headers.TryGetValue("X-Api-Key", out var given)) return Task.FromResult(AuthenticateResult.NoResult());
        var ok = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given.ToString()), Encoding.UTF8.GetBytes(expected));
        if (!ok) return Task.FromResult(AuthenticateResult.Fail("clave inválida"));
        var identity = new ClaimsIdentity([new Claim(Claims.PrincipalType, "autoclient"), new Claim("name", Actor.Taller.Name)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
