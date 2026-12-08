using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Platform;
using AutoStock.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AutoStock.Integration.Tests;

/// <summary>
/// API real contra PostgreSQL. La base sale de AUTOSTOCK_TEST_DB y se borra y recrea al empezar, así
/// que su nombre debe contener "test" (protección contra apuntar a una base de verdad).
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public static readonly string? ConnectionString = Environment.GetEnvironmentVariable("AUTOSTOCK_TEST_DB");
    public static bool Configured => !string.IsNullOrWhiteSpace(ConnectionString);

    private WebApplicationFactory<Program>? factory;
    /// <summary>Correos que la API habría enviado (códigos, enlaces de contraseña).</summary>
    public FakeMail Mail { get; } = new();
    public WebApplicationFactory<Program> Factory => factory!;
    public IServiceProvider Services => factory!.Services;

    public async ValueTask InitializeAsync()
    {
        if (!Configured) return;
        var database = new NpgsqlConnectionStringBuilder(ConnectionString).Database ?? "";
        if (!database.Contains("test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"AUTOSTOCK_TEST_DB apunta a '{database}': el nombre debe contener 'test'.");

        await using (var db = new AutoStockDbContext(new DbContextOptionsBuilder<AutoStockDbContext>()
                         .UseNpgsql(ConnectionString).UseSnakeCaseNamingConvention().Options))
            await db.Database.EnsureDeletedAsync();

        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Default", ConnectionString);
            b.UseSetting("DATABASE_URL", "");
            b.UseSetting("MIGRATE_ON_START", "true");
            b.UseSetting("Cors:Origins", "http://localhost");
            b.UseSetting("App:AdminLoginCode", "true");
            b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(Mail));
        });
        _ = factory.Server; // arranca: migra y siembra
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null) await factory.DisposeAsync();
    }

    /// <summary>Alcance de servicios trabajando en un local (por omisión, el principal).</summary>
    public IServiceScope TenantScope(Guid? tenant = null)
    {
        var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenant ?? Tenant.DefaultId);
        return scope;
    }

    /// <summary>Crea una persona con ese rol (en el local indicado) y devuelve un cliente HTTP con su sesión.</summary>
    public async Task<HttpClient> ClientAsAsync(Role role, string name, Guid? tenant = null)
    {
        var tid = tenant ?? Tenant.DefaultId;
        using var scope = TenantScope(tid);
        var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = new User(name, $"{Guid.NewGuid():N}@prueba.test", role, null, null, DateTimeOffset.UtcNow);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var client = factory!.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            tokens.CreateAccessToken(user.Id, PrincipalType.User, user.FullName, user.Email, user.Role, user.SecurityStamp, tid));
        return client;
    }

    /// <summary>Cliente HTTP con sesión de superadmin (panel de control).</summary>
    public async Task<HttpClient> SuperadminAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var s = new SupportAccount($"{Guid.NewGuid():N}@soporte.test", "Soporte (desarrollador)", "x");
        db.SupportAccounts.Add(s);
        await db.SaveChangesAsync();
        var client = factory!.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            tokens.CreateAccessToken(s.Id, PrincipalType.Support, s.Name, s.Email, null, s.SecurityStamp, null));
        return client;
    }
}

public static class HttpExtensions
{
    public static async Task<T> PostOk<T>(this HttpClient http, string url, object body, bool idempotent = true)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json.Options) };
        if (idempotent) req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var res = await http.SendAsync(req);
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{url} → {(int)res.StatusCode}: {text}");
        return JsonSerializer.Deserialize<T>(text, Json.Options)!;
    }

    public static async Task<T> GetOk<T>(this HttpClient http, string url)
    {
        using var res = await http.GetAsync(url);
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{url} → {(int)res.StatusCode}: {text}");
        return JsonSerializer.Deserialize<T>(text, Json.Options)!;
    }

    public static async Task<(int Status, string Code)> PostError(this HttpClient http, string url, object body)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json.Options) };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var res = await http.SendAsync(req);
        var json = await res.Content.ReadAsStringAsync();
        var code = res.Content.Headers.ContentType?.MediaType?.Contains("json") == true && json.Length > 0
            ? JsonDocument.Parse(json).RootElement.TryGetProperty("code", out var c) ? c.GetString() ?? "" : ""
            : "";
        return ((int)res.StatusCode, code);
    }
}

public sealed class FakeMail : IEmailSender
{
    public ConcurrentQueue<(string To, string Subject, string Html)> Sent { get; } = new();
    public Task SendAsync(string to, string subject, string html, CancellationToken ct = default)
    {
        Sent.Enqueue((to, subject, html));
        return Task.CompletedTask;
    }
    public (string To, string Subject, string Html) LastTo(string to) => Sent.Last(m => m.To == to);
}
