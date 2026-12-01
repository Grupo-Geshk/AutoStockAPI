using AutoStock.Domain.Common;

namespace AutoStock.Domain.Audit;

/// <summary>
/// Registro de todo cambio: quién, cuándo, antes y después. El historial sale de aquí y del libro
/// de movimientos. Solo se inserta.
/// </summary>
public sealed class AuditEntry
{
    private AuditEntry() { ActorName = Action = EntityType = Area = ""; }

    public AuditEntry(DateTimeOffset at, Actor actor, string area, string action, string entityType, string? entityId, string? entityRef,
        string? before = null, string? after = null, string? detail = null, string? ip = null, string? correlationId = null)
    {
        At = at; ActorType = actor.Type; ActorId = actor.Id; ActorName = actor.Name; Area = area; Action = action;
        EntityType = entityType; EntityId = entityId; EntityRef = entityRef; Before = before; After = after; Detail = detail; Ip = ip; CorrelationId = correlationId;
    }

    public long Id { get; private set; }
    public DateTimeOffset At { get; private set; }
    public ActorType ActorType { get; private set; }
    public Guid? ActorId { get; private set; }
    public string ActorName { get; private set; }
    /// <summary>Área del historial: Ventas, Bodega, Caja, Compras, Taller, Usuarios, Catálogo…</summary>
    public string Area { get; private set; }
    /// <summary>alta | cambio | rol | activo | inactivo | clave | login…</summary>
    public string Action { get; private set; }
    public string EntityType { get; private set; }
    public string? EntityId { get; private set; }
    public string? EntityRef { get; private set; }
    public string? Before { get; private set; }
    public string? After { get; private set; }
    /// <summary>Frase para personas: "Cambió el rol de Secretaria a Administrador."</summary>
    public string? Detail { get; private set; }
    public string? Ip { get; private set; }
    public string? CorrelationId { get; private set; }
}

/// <summary>Evento para otro sistema (AutoClient, PAC, correo). Se envía después del commit, con reintentos.</summary>
public sealed class OutboxMessage
{
    private OutboxMessage() { Type = Payload = ""; }

    public OutboxMessage(string type, string payload, DateTimeOffset now)
    {
        Type = type; Payload = payload; OccurredAt = now; NextAttemptAt = now;
    }

    public long Id { get; private set; }
    public string Type { get; private set; }
    public string Payload { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    public void Done(DateTimeOffset now) => ProcessedAt = now;

    public void Failed(string error, DateTimeOffset now)
    {
        Attempts++;
        LastError = error.Length > 2000 ? error[..2000] : error;
        // Espera creciente: 30 s, 1 min, 2 min… hasta 1 hora
        NextAttemptAt = now.AddSeconds(Math.Min(3600, 30 * Math.Pow(2, Attempts - 1)));
    }
}

/// <summary>Mensajes ya procesados que vienen de AutoClient (evita duplicados).</summary>
public sealed class InboxMessage
{
    private InboxMessage() { MessageId = Source = ""; }
    public InboxMessage(string messageId, string source, DateTimeOffset now) { MessageId = messageId; Source = source; ReceivedAt = now; }
    public string MessageId { get; private set; }
    public string Source { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
}

/// <summary>Respuesta guardada para una Idempotency-Key: un reintento recibe lo mismo y no duplica.</summary>
public sealed class IdempotencyRecord
{
    private IdempotencyRecord() { Key = RequestHash = ""; }

    public IdempotencyRecord(string key, Guid? principalId, string requestHash, int status, string? body, DateTimeOffset now)
    {
        Key = key; PrincipalId = principalId; RequestHash = requestHash; StatusCode = status; ResponseBody = body; CreatedAt = now;
    }

    public string Key { get; private set; }
    public Guid? PrincipalId { get; private set; }
    public string RequestHash { get; private set; }
    public int StatusCode { get; private set; }
    public string? ResponseBody { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
