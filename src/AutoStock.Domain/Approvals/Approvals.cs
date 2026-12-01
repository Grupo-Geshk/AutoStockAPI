using AutoStock.Domain.Common;

namespace AutoStock.Domain.Approvals;

public enum ApprovalKind { Compra, Gasto, Ajuste, Conteo, Precio, Compat, Taller, Nota, Pedido, Caja, Deposito }
public enum ApprovalStatus { Pendiente, Aprobada, Rechazada }

/// <summary>
/// Bandeja de aprobaciones. Cada caso que necesita a un Administrador crea su fila en la misma
/// transacción; al decidir, se aplica en el módulo dueño. Un Administrador puede aprobar lo que él
/// mismo pidió: queda registrado quién pidió y quién decidió.
/// </summary>
public sealed class ApprovalRequest : Entity, IAudited
{
    private ApprovalRequest() { SubjectRef = Title = RequestedByName = ""; }

    public ApprovalRequest(ApprovalKind kind, Guid subjectId, string subjectRef, string title, decimal? amount, Actor requestedBy, DateTimeOffset now, IEnumerable<string>? flags = null)
    {
        Kind = kind; SubjectId = subjectId; SubjectRef = subjectRef; Title = title; Amount = amount;
        RequestedById = requestedBy.Id; RequestedByName = requestedBy.Name; RequestedAt = now;
        Flags = flags?.ToList() ?? [];
        Status = ApprovalStatus.Pendiente;
    }

    public ApprovalKind Kind { get; private set; }
    public Guid SubjectId { get; private set; }
    public string SubjectRef { get; private set; }
    public string Title { get; private set; }
    public decimal? Amount { get; private set; }
    public List<string> Flags { get; private set; } = [];
    public Guid? RequestedById { get; private set; }
    public string RequestedByName { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public ApprovalStatus Status { get; private set; }
    public Stamp? Decided { get; private set; }
    public string? Note { get; private set; }

    public string AuditRef => $"{Kind} {SubjectRef}";
    public bool SelfApproved => Decided?.ById is { } d && d == RequestedById;

    public void Decide(bool approve, string? note, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == ApprovalStatus.Pendiente, "aprobacion.decidida", "Esta solicitud ya se decidió.");
        Rule.Ensure(approve || (note?.Trim().Length ?? 0) >= 5, "aprobacion.motivo", "Para rechazar, escribe el motivo (al menos 5 letras).");
        Status = approve ? ApprovalStatus.Aprobada : ApprovalStatus.Rechazada;
        Decided = by.Now(now);
        Note = note;
    }

    /// <summary>Se cierra sola cuando el caso deja de necesitarla (p. ej. se canceló el documento).</summary>
    public void Withdraw(DateTimeOffset now)
    {
        if (Status != ApprovalStatus.Pendiente) return;
        Status = ApprovalStatus.Rechazada;
        Decided = Actor.System.Now(now);
        Note = "Retirada: el documento ya no la necesita.";
    }
}
