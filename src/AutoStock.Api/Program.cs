using System.Text;
using System.Threading.RateLimiting;
using AutoStock.Api.Endpoints;
using AutoStock.Api.Http;
using AutoStock.Api.Jobs;
using AutoStock.Api.Security;
using AutoStock.Application;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Identity;
using AutoStock.Infrastructure;
using AutoStock.Infrastructure.Persistence;
using AutoStock.Infrastructure.Seed;
using AutoStock.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Serilog;

// .env local (en Railway las variables vienen del servicio)
DotNetEnv.Env.NoClobber().Load();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration).Enrich.FromLogContext().WriteTo.Console());

// Railway asigna el puerto en PORT
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } port) builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

var config = builder.Configuration;
builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<ITenantContext, TenantContext>();

builder.Services.ConfigureHttpJsonOptions(o =>
{
    var j = Json.Options;
    o.SerializerOptions.PropertyNamingPolicy = j.PropertyNamingPolicy;
    o.SerializerOptions.DefaultIgnoreCondition = j.DefaultIgnoreCondition;
    foreach (var c in j.Converters) o.SerializerOptions.Converters.Add(c);
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ErrorHandler>();

// ---- Autenticación: JWT para personas, X-Api-Key para AutoClient ---------------------------------
var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwt.Key.Length < 32)
{
    if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
        throw new InvalidOperationException("Falta Jwt__Key (al menos 32 caracteres).");
    jwt.Key = "clave-solo-para-desarrollo-local-0123456789";
    builder.Services.PostConfigure<JwtOptions>(o => o.Key = jwt.Key);
}
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "name",
        };
        o.Events = new JwtBearerEvents { OnTokenValidated = StampValidation.ValidateAsync };
    })
    .AddScheme<AuthenticationSchemeOptions, ApiKeyHandler>(ApiKeyHandler.SchemeName, null);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("staff", p => p.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser())
    .AddPolicy("autoclient", p => p.AddAuthenticationSchemes(ApiKeyHandler.SchemeName).RequireClaim(Claims.PrincipalType, "autoclient"));

// ---- Límites de peticiones ---------------------------------------------------------------------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("photos", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("public", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});

// ---- CORS: solo el front de Auto Stock -----------------------------------------------------------
var origins = (config["Cors:Origins"] ?? "http://localhost:5174").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()
    .WithExposedHeaders("Idempotent-Replay")));

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SupportNonNullableReferenceTypes();
    o.CustomSchemaIds(t => t.FullName!.Replace("AutoStock.", "").Replace("+", "."));
});
builder.Services.AddHealthChecks().AddNpgSql(AutoStock.Infrastructure.DependencyInjection.ConnectionString(config), name: "postgres");

if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<ExpireQuotesJob>();
    builder.Services.AddHostedService<OutboxDispatcher>();
    builder.Services.AddHostedService<CleanupJob>();
}

var app = builder.Build();

app.UseForwardedHeaders();
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
if (config.GetValue("Swagger:Enabled", app.Environment.IsDevelopment()))
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.DocumentTitle = "Auto Stock API");
}
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Ok(new { name = "Auto Stock API", status = "ok" })).ExcludeFromDescription();
app.MapAutoStock();

// Migraciones y datos iniciales al arrancar (MIGRATE_ON_START=false para hacerlo aparte con el bundle)
if (config.GetValue("MIGRATE_ON_START", true))
{
    var scopes = app.Services.GetRequiredService<IServiceScopeFactory>();
    using (var scope = scopes.CreateScope())
    {
        await scope.ServiceProvider.GetRequiredService<AutoStockDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedGlobalAsync();
        await scope.ServiceProvider.GetRequiredService<IdentityService>().EnsureSupportAccountAsync(config["SUPPORT_EMAIL"], config["SUPPORT_PASSWORD"], default);
    }
    // Cada local con sus datos iniciales (solo agrega lo que falta)
    foreach (var tenant in await AutoStock.Api.Jobs.Tenants.AllAsync(scopes, default))
    {
        using var scope = AutoStock.Api.Jobs.Tenants.Scope(scopes, tenant);
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedTenantAsync();
    }
    // El primer Administrador es del local principal
    using (var scope = AutoStock.Api.Jobs.Tenants.Scope(scopes, AutoStock.Domain.Platform.Tenant.DefaultId))
    {
        // En una base nueva el local principal toma el nombre comercial de su configuración
        var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
        var main = await db.Tenants.FirstAsync(t => t.Id == AutoStock.Domain.Platform.Tenant.DefaultId);
        if (main.Name == "Mi autorepuesto" && await db.Business.Select(b => b.TradeName).FirstOrDefaultAsync() is { Length: > 0 } trade)
        {
            main.Rename(trade);
            await db.SaveChangesAsync();
        }
        await Bootstrap.EnsureFirstAdminAsync(scope.ServiceProvider, config);
    }
}

app.Run();

/// <summary>Para las pruebas de integración (WebApplicationFactory).</summary>
public partial class Program;

internal static class Bootstrap
{
    /// <summary>
    /// Primera cuenta de Administrador (ADMIN_EMAIL + ADMIN_NAME) si todavía no hay ninguna. Mientras esa
    /// cuenta no tenga contraseña, cada arranque le genera un enlace nuevo (correo y log) para crearla.
    /// </summary>
    public static async Task EnsureFirstAdminAsync(IServiceProvider sp, IConfiguration config)
    {
        var email = config["ADMIN_EMAIL"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email)) return;
        var db = sp.GetRequiredService<AutoStockDbContext>();
        var clock = sp.GetRequiredService<IClock>();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            // Solo si el local principal no tiene cuentas y el correo no es de otro local
            if (await db.Users.AnyAsync() || await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email)) return;
            user = new AutoStock.Domain.Identity.User(config["ADMIN_NAME"] ?? "Administrador", email,
                AutoStock.Domain.Identity.Role.Admin, null, null, clock.Now);
            db.Users.Add(user);
        }
        else if (user.PasswordHash is not null) return;
        var tokens = sp.GetRequiredService<ITokenService>();
        var options = sp.GetRequiredService<AppOptions>();
        var token = tokens.NewOpaqueToken();
        db.PasswordResets.Add(new AutoStock.Domain.Identity.PasswordReset(user.Id, tokens.Hash(token), clock.Now, TimeSpan.FromHours(72), AutoStock.Domain.Common.Actor.System));
        await db.SaveChangesAsync();
        var link = $"{options.PublicBaseUrl.TrimEnd('/')}/clave?token={Uri.EscapeDataString(token)}";
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("Bootstrap")
            .LogWarning("ENLACE-ADMIN {Email} (vence en 72 h): {Link}", user.Email, link);
        await sp.GetRequiredService<IEmailSender>().SendAsync(user.Email, "Tu cuenta de Auto Stock",
            $"<p>Crea tu contraseña de Administrador aquí (vence en 72 horas):</p><p><a href=\"{link}\">{link}</a></p>");
    }
}
