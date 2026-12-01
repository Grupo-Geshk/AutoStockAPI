using AutoStock.Domain.Common;

namespace AutoStock.Domain.Returns;

public enum ReturnStatus { Recibida, PorVerificar, EnGarantia, Cerrada }
public enum ReturnKind { Garantia, Cambio, Error }
public enum ClientResolution { Nota, Cambio, NoProcede }
public enum FaultCause { Fabrica, Local, Cliente }
public enum ReturnOutcome { Garantia, Reintegrar, Baja }

/// <summary>
/// Devolución del cliente. Todo lo devuelto entra a Cuarentena.
/// recibida → se resuelve con el cliente (nota, cambio o no procede) → verificación interna
/// (garantía al proveedor, reintegro al stock o baja) → cerrada.
/// </summary>
public sealed class Return : Entity, IAudited
{
    private Return() { Number = Reason = ReceivedByName = ""; }

    public Return(string number, Guid? documentId, string? saleRef, Guid? clientId, Guid productId, decimal qty, decimal price, ReturnKind kind, string reason, List<string> unitCodes, Actor by, DateTimeOffset now)
    {
        Number = number; DocumentId = documentId; SaleRef = saleRef; ClientId = clientId; ProductId = productId; Qty = qty; Price = price;
        Kind = kind; Reason = reason; UnitCodes = unitCodes; ReceivedById = by.Id; ReceivedByName = by.Name; ReceivedAt = now;
        Status = ReturnStatus.Recibida;
    }

    public string Number { get; private set; }
    public Guid? DocumentId { get; private set; }
    public string? SaleRef { get; private set; }
    public Guid? ClientId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Qty { get; private set; }
    /// <summary>Precio cobrado por unidad (sin ITBMS).</summary>
    public decimal Price { get; private set; }
    public ReturnKind Kind { get; private set; }
    public string Reason { get; private set; }
    public List<string> UnitCodes { get; private set; } = [];
    public ReturnStatus Status { get; private set; }
    public Guid? ReceivedById { get; private set; }
    public string ReceivedByName { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }

    public ClientResolution? Resolution { get; private set; }
    public string? ResolutionNote { get; private set; }
    public Stamp? Resolved { get; private set; }
    public List<string> ExchangeUnitCodes { get; private set; } = [];

    public FaultCause? Cause { get; private set; }
    public bool? Works { get; private set; }
    public ReturnOutcome? Outcome { get; private set; }
    public string? VerificationNote { get; private set; }
    public Stamp? VerifiedStamp { get; private set; }
    public Guid? ClaimId { get; private set; }

    public string AuditRef => Number;

    /// <summary>Monto de la nota de crédito: lo devuelto al precio cobrado, con ITBMS.</summary>
    public decimal CreditAmount(decimal itbmsRate) => Money.R2(Qty * Price * (1 + itbmsRate));

    public void ResolveWithClient(ClientResolution how, string? note, Actor by, DateTimeOffset now, List<string>? exchangeUnits = null)
    {
        Rule.Ensure(Status == ReturnStatus.Recibida, "devolucion.resuelta", "Esta devolución ya se resolvió con el cliente.");
        Resolution = how;
        ResolutionNote = note;
        Resolved = by.Now(now);
        ExchangeUnitCodes = exchangeUnits ?? [];
        Status = how == ClientResolution.NoProcede ? ReturnStatus.Cerrada : ReturnStatus.PorVerificar;
    }

    public void Verify(FaultCause cause, bool works, ReturnOutcome outcome, string? note, Actor by, DateTimeOffset now, Guid? claimId)
    {
        Rule.Ensure(Status == ReturnStatus.PorVerificar, "devolucion.no_por_verificar", "Esta devolución no está por verificar.");
        Cause = cause; Works = works; Outcome = outcome; VerificationNote = note; VerifiedStamp = by.Now(now); ClaimId = claimId;
        Status = outcome == ReturnOutcome.Garantia ? ReturnStatus.EnGarantia : ReturnStatus.Cerrada;
    }

    public void CloseFromClaim() => Status = ReturnStatus.Cerrada;
}

public enum CreditStatus { PorAprobar, Emitida, Rechazada }

/// <summary>Nota de crédito al cliente. La aprueba un Administrador; puede pagarse en efectivo desde Caja.</summary>
public sealed class CreditNote : Entity, IAudited
{
    private CreditNote() { Number = Reason = RequestedByName = ""; }

    public CreditNote(string number, Guid returnId, decimal amount, string reason, Actor by, DateTimeOffset now)
    {
        Number = number; ReturnId = returnId; Amount = amount; Reason = reason; RequestedById = by.Id; RequestedByName = by.Name; RequestedAt = now;
        Status = CreditStatus.PorAprobar;
    }

    public string Number { get; private set; }
    public Guid ReturnId { get; private set; }
    public decimal Amount { get; private set; }
    public string Reason { get; private set; }
    public CreditStatus Status { get; private set; }
    public Guid? RequestedById { get; private set; }
    public string RequestedByName { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public Stamp? Decided { get; private set; }
    public DateTimeOffset? RefundedAt { get; private set; }
    public Guid? RefundMoveId { get; private set; }

    public string AuditRef => Number;

    public void Decide(bool approve, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == CreditStatus.PorAprobar, "nota.decidida", "Esta nota de crédito ya se decidió.");
        Status = approve ? CreditStatus.Emitida : CreditStatus.Rechazada;
        Decided = by.Now(now);
    }

    public void Refund(Guid moveId, DateTimeOffset now)
    {
        Rule.Ensure(Status == CreditStatus.Emitida, "nota.no_emitida", "La nota de crédito no está aprobada.");
        Rule.Ensure(RefundedAt is null, "nota.pagada", "Esta nota de crédito ya se pagó.");
        RefundedAt = now;
        RefundMoveId = moveId;
    }
}

public enum ClaimStatus { PorEnviar, Enviada, Repuesta, Credito, Rechazada }
public enum ClaimAnswer { Repuso, Credito, Rechazo }

/// <summary>Garantía o devolución del local al proveedor.</summary>
public sealed class SupplierClaim : Entity, IAudited
{
    private SupplierClaim() { Number = Reason = CreatedByName = ""; }

    public SupplierClaim(string number, Guid productId, decimal qty, List<string> unitCodes, Guid? supplierId, string reason, Guid? returnId, Actor by, DateTimeOffset now)
    {
        Number = number; ProductId = productId; Qty = qty; UnitCodes = unitCodes; SupplierId = supplierId; Reason = reason; ReturnId = returnId;
        CreatedById = by.Id; CreatedByName = by.Name; CreatedAt = now; Status = ClaimStatus.PorEnviar;
    }

    public string Number { get; private set; }
    public Guid? ReturnId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Qty { get; private set; }
    public List<string> UnitCodes { get; private set; } = [];
    public Guid? SupplierId { get; private set; }
    public string Reason { get; private set; }
    public ClaimStatus Status { get; private set; }
    public Guid? CreatedById { get; private set; }
    public string CreatedByName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Stamp? Sent { get; private set; }
    public Stamp? Answered { get; private set; }
    public string? AnswerNote { get; private set; }

    public string AuditRef => Number;
    public bool IsOpen => Status is ClaimStatus.PorEnviar or ClaimStatus.Enviada;

    public void MarkSent(Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == ClaimStatus.PorEnviar, "garantia.enviada", "Esta garantía ya se envió.");
        Status = ClaimStatus.Enviada;
        Sent = by.Now(now);
    }

    public void Answer(ClaimAnswer answer, string? note, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == ClaimStatus.Enviada, "garantia.no_enviada", "La garantía todavía no se envió al proveedor.");
        Status = answer switch { ClaimAnswer.Repuso => ClaimStatus.Repuesta, ClaimAnswer.Credito => ClaimStatus.Credito, _ => ClaimStatus.Rechazada };
        Answered = by.Now(now);
        AnswerNote = note;
    }
}
