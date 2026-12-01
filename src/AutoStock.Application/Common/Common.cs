using System.Text.Json;
using System.Text.Json.Serialization;
using AutoStock.Application.Abstractions;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Audit;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Common;

public static class Json
{
    /// <summary>Mismo formato que la API: camelCase y enums en snake_case ("precio_por_autorizar").</summary>
    public static readonly JsonSerializerOptions Options = Create();

    public static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        return o;
    }

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T? Read<T>(string? json) => string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, Options);
}

public static class Guard
{
    public static void Require(ICurrentUser me, Permission p)
    {
        if (!me.Can(p)) throw new BusinessRuleException("permiso.denegado", "Tu rol no permite esta acción.", 403);
    }
}

public static class DbExtensions
{
    public static async Task<T> FindOr404Async<T>(this IQueryable<T> q, Guid id, string what, string label, CancellationToken ct) where T : Entity
        => await q.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound(what, $"No existe {label}.");

    public static Task<BusinessRules> RulesAsync(this IAppDbContext db, CancellationToken ct) =>
        db.Rules.SingleAsync(ct);

    public static async Task<decimal> ItbmsAsync(this IAppDbContext db, CancellationToken ct) =>
        (await db.Billing.SingleAsync(ct)).ItbmsRate;

    public static void Log(this IAppDbContext db, ICurrentUser me, DateTimeOffset now, string area, string action, string entityType, string? entityId, string? entityRef, string detail)
        => db.AuditEntries.Add(new AuditEntry(now, me.Actor, area, action, entityType, entityId, entityRef, detail: detail, ip: me.Ip));

    public static ApprovalRequest RequestApproval(this IAppDbContext db, ApprovalKind kind, Guid subjectId, string subjectRef, string title, decimal? amount, Actor by, DateTimeOffset now, IEnumerable<string>? flags = null)
    {
        var a = new ApprovalRequest(kind, subjectId, subjectRef, title, amount, by, now, flags);
        db.Approvals.Add(a);
        return a;
    }

    public static void Enqueue(this IAppDbContext db, string type, object payload, DateTimeOffset now) =>
        db.Outbox.Add(new OutboxMessage(type, Json.Write(payload), now));
}

/// <summary>Página de resultados.</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int Skip, int Take);
