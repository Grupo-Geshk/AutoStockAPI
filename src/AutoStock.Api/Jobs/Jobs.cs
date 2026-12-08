using System.Text.Json;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Sales;
using AutoStock.Domain.Sales;
using AutoStock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Api.Jobs;

/// <summary>Cada 15 minutos: vence cotizaciones y libera reservas de cotizaciones aprobadas sin pago.</summary>
public sealed class ExpireQuotesJob(IServiceScopeFactory scopes, ILogger<ExpireQuotesJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try
            {
                // Local por local, cada uno con su propio alcance
                foreach (var tenant in await Tenants.ActiveAsync(scopes, stop))
                {
                    using var scope = Tenants.Scope(scopes, tenant);
                    var n = await scope.ServiceProvider.GetRequiredService<SalesService>().ExpireAsync(stop);
                    if (n > 0) log.LogInformation("Cotizaciones vencidas o liberadas en {Tenant}: {Count}", tenant, n);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Falló el vencimiento de cotizaciones"); }
        }
        while (await timer.WaitForNextTickAsync(stop));
    }
}

/// <summary>
/// Envía los eventos pendientes después del commit: facturas al PAC y movimientos del Taller a
/// AutoClient. Si un destino no está configurado, el evento espera (no se pierde).
/// </summary>
public sealed class OutboxDispatcher(IServiceScopeFactory scopes, ILogger<OutboxDispatcher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        while (await timer.WaitForNextTickAsync(stop))
        {
            try { await RunOnceAsync(stop); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Falló el envío de eventos"); }
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AutoStockDbContext>();
        var clock = sp.GetRequiredService<IClock>();
        var fiscal = sp.GetRequiredService<IFiscalProvider>();
        var autoclient = sp.GetRequiredService<IAutoClientGateway>();
        // Con reintentos de Npgsql (producción) la transacción tiene que ir dentro de la estrategia
        await db.Database.CreateExecutionStrategy().ExecuteAsync(ct, c => DispatchAsync(db, clock, fiscal, autoclient, c));
    }

    private async Task DispatchAsync(AutoStockDbContext db, IClock clock, IFiscalProvider fiscal, IAutoClientGateway autoclient, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var now = clock.Now;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // SKIP LOCKED: si hay dos instancias, cada una toma mensajes distintos
        // Eventos de todos los locales
        var batch = await db.Outbox.FromSqlRaw(
            "SELECT * FROM integration.outbox WHERE processed_at IS NULL AND next_attempt_at <= now() ORDER BY id LIMIT 20 FOR UPDATE SKIP LOCKED")
            .IgnoreQueryFilters().ToListAsync(ct);
        foreach (var m in batch)
        {
            try
            {
                var tenant = db.TenantOf(m);
                if (m.Type == "factura.emitir")
                {
                    if (!fiscal.IsConfigured) continue;
                    var invoiceId = JsonDocument.Parse(m.Payload).RootElement.GetProperty("invoiceId").GetGuid();
                    var r = await fiscal.IssueInvoiceAsync(invoiceId, ct);
                    var inv = await db.Invoices.IgnoreQueryFilters().FirstAsync(i => i.Id == invoiceId, ct);
                    inv.SetFiscal(r.Ok ? FiscalStatus.Autorizada : FiscalStatus.Rechazada, r.Cufe, r.QrUrl, r.RawResponse);
                    if (!r.Ok) throw new InvalidOperationException(r.Error ?? "El PAC rechazó la factura.");
                }
                else if (m.Type.StartsWith("taller.", StringComparison.Ordinal))
                {
                    // AutoClient (Taller) está conectado solo al local principal
                    if (tenant != AutoStock.Domain.Platform.Tenant.DefaultId) { m.Done(now); continue; }
                    if (!autoclient.IsConfigured) continue;
                    await autoclient.PublishAsync(m.Type, m.Payload, ct);
                }
                m.Done(now);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                m.Failed(ex.Message, now);
                log.LogWarning("Evento {Id} ({Type}) falló, intento {Attempt}: {Error}", m.Id, m.Type, m.Attempts, ex.Message);
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}

/// <summary>Limpieza diaria: claves de idempotencia, códigos y enlaces vencidos.</summary>
public sealed class CleanupJob(IServiceScopeFactory scopes, ILogger<CleanupJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        while (await timer.WaitForNextTickAsync(stop))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
                var now = DateTimeOffset.UtcNow;
                await db.Idempotency.IgnoreQueryFilters().Where(x => x.CreatedAt < now.AddDays(-2)).ExecuteDeleteAsync(stop);
                await db.LoginOtps.Where(x => x.ExpiresAt < now.AddDays(-1)).ExecuteDeleteAsync(stop);
                await db.TrustedDevices.Where(x => x.ExpiresAt < now).ExecuteDeleteAsync(stop);
                await db.Sessions.Where(x => x.ExpiresAt < now.AddDays(-30)).ExecuteDeleteAsync(stop);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Falló la limpieza"); }
        }
    }
}

/// <summary>Ayuda para trabajar local por local fuera de una petición.</summary>
public static class Tenants
{
    public static async Task<List<Guid>> ActiveAsync(IServiceScopeFactory scopes, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
        return await db.Tenants.AsNoTracking().Where(t => t.Status == AutoStock.Domain.Platform.TenantStatus.Activo).Select(t => t.Id).ToListAsync(ct);
    }

    public static async Task<List<Guid>> AllAsync(IServiceScopeFactory scopes, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AutoStockDbContext>().Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct);
    }

    public static IServiceScope Scope(IServiceScopeFactory scopes, Guid tenant)
    {
        var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenant);
        return scope;
    }
}
