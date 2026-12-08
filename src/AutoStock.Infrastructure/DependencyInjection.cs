using AutoStock.Application.Abstractions;
using AutoStock.Infrastructure.Pdf;
using AutoStock.Infrastructure.Persistence;
using AutoStock.Infrastructure.Seed;
using AutoStock.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AutoStock.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Base de datos, seguridad e integraciones. La cadena de conexión sale de ConnectionStrings:Default
    /// o, en Railway, de DATABASE_URL (postgresql://usuario:clave@host:puerto/base).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = ConnectionString(config);
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<AuditInterceptor>();
        services.AddDbContext<AutoStockDbContext>((sp, o) => o
            .UseNpgsql(cs, npg =>
            {
                npg.MigrationsHistoryTable("__ef_migrations", "public");
                npg.EnableRetryOnFailure(3);
            })
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditInterceptor>()));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AutoStockDbContext>());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ISequenceService, SequenceService>();
        services.AddScoped<DbSeeder>();
        services.AddScoped<ITenantSeeder>(sp => sp.GetRequiredService<DbSeeder>());

        services.Configure<JwtOptions>(config.GetSection("Jwt"));
        services.Configure<EmailOptions>(config.GetSection("Resend"));
        services.Configure<AutoClientOptions>(config.GetSection("AutoClient"));
        services.Configure<AppOptions>(config.GetSection("App"));
        services.AddSingleton(sp =>
        {
            var app = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AppOptions>>().Value;
            app.AdminLoginCode ??= !string.IsNullOrWhiteSpace(config["Resend:ApiKey"]);
            return app;
        });

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddHttpClient<IEmailSender, EmailSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient<IAutoClientGateway, AutoClientGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<IFiscalProvider, NullFiscalProvider>();
        services.AddSingleton<IPdfRenderer, ClientSheetPdf>();
        return services;
    }

    public static string ConnectionString(IConfiguration config)
    {
        var url = config["DATABASE_URL"];
        if (!string.IsNullOrWhiteSpace(url) && url.StartsWith("postgres", StringComparison.OrdinalIgnoreCase))
        {
            var u = new Uri(url);
            var userInfo = u.UserInfo.Split(':', 2);
            return $"Host={u.Host};Port={(u.Port > 0 ? u.Port : 5432)};Database={u.AbsolutePath.TrimStart('/')};" +
                   $"Username={Uri.UnescapeDataString(userInfo[0])};Password={Uri.UnescapeDataString(userInfo.ElementAtOrDefault(1) ?? "")};" +
                   "SSL Mode=Prefer;Trust Server Certificate=true";
        }
        return config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Falta la conexión a la base: ConnectionStrings__Default o DATABASE_URL.");
    }
}
