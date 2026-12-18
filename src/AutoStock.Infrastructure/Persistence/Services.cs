using System.Text.Json;
using AutoStock.Application.Abstractions;
using AutoStock.Domain.Audit;
using AutoStock.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace AutoStock.Infrastructure.Persistence;

public sealed class SystemClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
}

/// <summary>Transacción por caso de uso. Si ya hay una abierta (un servicio que llama a otro) se reutiliza.</summary>
public sealed class UnitOfWork(AutoStockDbContext db) : IUnitOfWork
{
    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is not null) return await work();
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
            try
            {
                var result = await work();
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return result;
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    public Task InTransactionAsync(Func<Task> work, CancellationToken ct = default) =>
        InTransactionAsync<bool>(async () => { await work(); return true; }, ct);
}

/// <summary>
/// Numeración sin huecos: UPDATE … RETURNING bloquea la fila de la secuencia hasta el commit, así dos
/// ventas simultáneas nunca reciben el mismo número y un rollback no deja huecos.
/// </summary>
public sealed class SequenceService(AutoStockDbContext db) : ISequenceService
{
    public async Task<string> NextAsync(string name, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("La numeración necesita una transacción.");
        // Cada local tiene su propia numeración
        var tenant = db.CurrentTenantId;
        var row = await db.Database.SqlQuery<SeqRow>(
            $"UPDATE config.sequences SET next = next + 1 WHERE tenant_id = {tenant} AND name = {name} RETURNING prefix AS \"Prefix\", next - 1 AS \"Value\", pad AS \"Pad\"")
            .ToListAsync(ct);
        if (row.Count == 0) throw new InvalidOperationException($"No existe la secuencia '{name}'.");
        var r = row[0];
        return DocNumber.Format(r.Prefix, r.Value, r.Pad);
    }

    public async Task<List<string>> NextManyAsync(string name, int count, CancellationToken ct = default)
    {
        if (count <= 0) return [];
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("La numeración necesita una transacción.");
        var tenant = db.CurrentTenantId;
        var row = await db.Database.SqlQuery<SeqRow>(
            $"UPDATE config.sequences SET next = next + {count} WHERE tenant_id = {tenant} AND name = {name} RETURNING prefix AS \"Prefix\", next - {count} AS \"Value\", pad AS \"Pad\"")
            .ToListAsync(ct);
        if (row.Count == 0) throw new InvalidOperationException($"No existe la secuencia '{name}'.");
        var r = row[0];
        return [.. Enumerable.Range(0, count).Select(i => DocNumber.Format(r.Prefix, r.Value + i, r.Pad))];
    }

    private sealed record SeqRow(string Prefix, long Value, int Pad);
}

/// <summary>
/// Auditoría automática: cada alta o cambio de una entidad IAudited deja una fila con antes/después.
/// Las frases para personas (Detail) las agregan los servicios con db.Log.
/// </summary>
public sealed class AuditInterceptor(ICurrentUser me, IClock clock) : SaveChangesInterceptor
{
    private static readonly string[] Skip = ["Version", "SecurityStamp", "PasswordHash", "FailedLogins", "LastLoginAt"];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (e.Context is AutoStockDbContext db) Capture(db);
        return base.SavingChangesAsync(e, result, ct);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result)
    {
        if (e.Context is AutoStockDbContext db) Capture(db);
        return base.SavingChanges(e, result);
    }

    private void Capture(AutoStockDbContext db)
    {
        var now = clock.Now;
        var entries = db.ChangeTracker.Entries().Where(x => x.Entity is IAudited && x.State is EntityState.Added or EntityState.Modified).ToList();
        foreach (var x in entries)
        {
            var changed = x.State == EntityState.Added
                ? x.Properties.Where(p => !Skip.Contains(p.Metadata.Name)).ToList()
                : x.Properties.Where(p => p.IsModified && !Skip.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue)).ToList();
            if (x.State == EntityState.Modified && changed.Count == 0) continue;
            var type = x.Entity.GetType().Name;
            var id = x.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey())?.CurrentValue?.ToString();
            var before = x.State == EntityState.Modified ? Json(changed, original: true) : null;
            var after = Json(changed, original: false);
            db.AuditEntries.Add(new AuditEntry(now, me.Actor, AreaOf(type), x.State == EntityState.Added ? "alta" : "cambio", type, id,
                ((IAudited)x.Entity).AuditRef, before, after, null, me.Ip));
        }
    }

    private static string Json(List<PropertyEntry> props, bool original) =>
        JsonSerializer.Serialize(props.ToDictionary(p => p.Metadata.Name, p => Plain(original ? p.OriginalValue : p.CurrentValue)));

    private static object? Plain(object? v) => v switch
    {
        null => null,
        Enum en => en.ToString(),
        string or bool or decimal or int or long or Guid or DateTimeOffset => v,
        _ => v.ToString(),
    };

    private static string AreaOf(string type) => type switch
    {
        "User" => "Usuarios",
        "Product" or "Category" or "Compatibility" => "Catálogo",
        "Lot" or "CycleCount" or "Adjustment" => "Bodega",
        "SalesDocument" or "SpecialOrder" => "Ventas",
        "Return" or "CreditNote" or "SupplierClaim" => "Devoluciones",
        "PurchaseOrder" or "Supplier" => "Compras",
        "CashSession" or "CashMove" or "Expense" => "Caja",
        "PartRequest" => "Taller",
        "ApprovalRequest" => "Aprobaciones",
        "Client" => "Clientes",
        _ => "Configuración",
    };
}
