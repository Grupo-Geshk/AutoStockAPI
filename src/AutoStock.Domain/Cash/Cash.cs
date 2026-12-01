using AutoStock.Domain.Common;
using AutoStock.Domain.Sales;

namespace AutoStock.Domain.Cash;

public enum CashSessionStatus { Abierta, Cerrada }
public enum CashReview { PorAprobar, Aprobada, Rechazada }

/// <summary>Billetes y monedas de Panamá (dólar y balboa).</summary>
public static class Denominations
{
    public static readonly IReadOnlyDictionary<string, decimal> Values = new Dictionary<string, decimal>
    {
        ["b100"] = 100, ["b50"] = 50, ["b20"] = 20, ["b10"] = 10, ["b5"] = 5, ["b1"] = 1,
        ["m1"] = 1, ["m050"] = 0.5m, ["m025"] = 0.25m, ["m010"] = 0.1m, ["m005"] = 0.05m, ["m001"] = 0.01m,
    };

    public static decimal Total(IReadOnlyDictionary<string, int> count)
    {
        foreach (var k in count.Keys)
            Rule.Ensure(Values.ContainsKey(k), "caja.denominacion", $"Denominación desconocida: {k}.");
        return Money.R2(count.Sum(kv => Values[kv.Key] * kv.Value));
    }
}

/// <summary>
/// Sesión de caja del autorepuesto. Los cobros del Taller no pasan por aquí (se manejan en AutoClient).
/// Una sola abierta a la vez (índice único parcial en la base).
/// </summary>
public sealed class CashSession : Entity, IAudited
{
    private CashSession() { Number = OpenedByName = ""; }

    public CashSession(string number, decimal openingTotal, string? openingCountJson, decimal? expectedFrom, string? note, Actor by, DateTimeOffset now)
    {
        Number = number;
        OpeningTotal = Money.R2(openingTotal);
        OpeningCountJson = openingCountJson;
        OpeningExpectedFrom = expectedFrom;
        OpeningNote = note;
        OpenedById = by.Id;
        OpenedByName = by.Name;
        OpenedAt = now;
        Status = CashSessionStatus.Abierta;
    }

    public string Number { get; private set; }
    public CashSessionStatus Status { get; private set; }
    public Guid? OpenedById { get; private set; }
    public string OpenedByName { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public decimal OpeningTotal { get; private set; }
    public string? OpeningCountJson { get; private set; }
    /// <summary>Lo que se dejó en el último cierre. Si no coincide con la apertura, se explica.</summary>
    public decimal? OpeningExpectedFrom { get; private set; }
    public string? OpeningNote { get; private set; }

    public Stamp? Closed { get; private set; }
    /// <summary>Por medio de pago: { "Efectivo": 952.5, "Tarjeta": 310 } (jsonb).</summary>
    public string? ExpectedJson { get; private set; }
    public string? CountedJson { get; private set; }
    public string? CashCountJson { get; private set; }
    public decimal? Difference { get; private set; }
    public decimal? LeftInDrawer { get; private set; }
    public decimal? Deposit { get; private set; }
    public string? CloseNote { get; private set; }
    public CashReview? Review { get; private set; }
    public Stamp? Reviewed { get; private set; }
    public string? ReviewNote { get; private set; }

    public bool IsOpen => Status == CashSessionStatus.Abierta;
    public string AuditRef => Number;

    public void Close(Actor by, DateTimeOffset now, string expectedJson, string countedJson, string? cashCountJson, decimal difference, decimal countedCash, decimal left, string? note, decimal diffLimit)
    {
        Rule.Ensure(IsOpen, "caja.cerrada", "La caja ya está cerrada.");
        Rule.Ensure(left >= 0 && left <= countedCash + Money.Cent, "caja.fondo", "El fondo que queda no puede ser mayor que el efectivo contado.");
        Rule.Ensure(Math.Abs(difference) <= diffLimit || !string.IsNullOrWhiteSpace(note), "caja.explicar",
            $"La diferencia supera B/. {diffLimit:0.00}: hay que explicarla.");
        Status = CashSessionStatus.Cerrada;
        Closed = by.Now(now);
        ExpectedJson = expectedJson;
        CountedJson = countedJson;
        CashCountJson = cashCountJson;
        Difference = Money.R2(difference);
        LeftInDrawer = Money.R2(left);
        Deposit = Money.R2(countedCash - left);
        CloseNote = note;
        Review = Math.Abs(difference) > diffLimit ? CashReview.PorAprobar : null;
    }

    public void Decide(bool approve, Actor by, DateTimeOffset now, string? note)
    {
        Rule.Ensure(Review == CashReview.PorAprobar, "caja.sin_revision", "Este cierre no espera revisión.");
        Review = approve ? CashReview.Aprobada : CashReview.Rechazada;
        Reviewed = by.Now(now);
        ReviewNote = note;
    }
}

public enum CashMoveType { Cambio, Retiro, Devolucion }
public enum CashMoveStatus { Registrado, PorConfirmar, Depositado, NoDepositado }

/// <summary>Movimiento manual de caja: entrada de cambio, retiro para depósito o devolución en efectivo.</summary>
public sealed class CashMove : Entity, IAudited
{
    private CashMove() { Number = ByName = Reason = ""; }

    public CashMove(string number, Guid sessionId, CashMoveType type, PaymentMethod method, decimal amount, string reason, string? reference, Actor by, DateTimeOffset now, Guid? creditNoteId = null)
    {
        Rule.Ensure(amount > 0, "caja.monto", "El monto debe ser mayor que cero.");
        Number = number; SessionId = sessionId; Type = type; Method = method; Amount = Money.R2(amount); Reason = reason; Ref = reference;
        ById = by.Id; ByName = by.Name; At = now; CreditNoteId = creditNoteId;
        // El retiro queda por confirmar hasta que Administración vea el depósito
        Status = type == CashMoveType.Retiro ? CashMoveStatus.PorConfirmar : CashMoveStatus.Registrado;
    }

    public string Number { get; private set; }
    public Guid SessionId { get; private set; }
    public CashMoveType Type { get; private set; }
    public PaymentMethod Method { get; private set; }
    public decimal Amount { get; private set; }
    public string Reason { get; private set; }
    public string? Ref { get; private set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public DateTimeOffset At { get; private set; }
    public CashMoveStatus Status { get; private set; }
    public Stamp? Confirmed { get; private set; }
    public string? DecisionNote { get; private set; }
    public Guid? CreditNoteId { get; private set; }

    public bool IsIn => Type == CashMoveType.Cambio;
    public string AuditRef => Number;

    public void Decide(bool deposited, Actor by, DateTimeOffset now, string? note)
    {
        Rule.Ensure(Status == CashMoveStatus.PorConfirmar, "caja.retiro_decidido", "Este retiro ya se confirmó.");
        Status = deposited ? CashMoveStatus.Depositado : CashMoveStatus.NoDepositado;
        Confirmed = by.Now(now);
        DecisionNote = note;
    }
}

public enum ExpenseArea { Repuestos, Taller, Compartido }
public enum ExpenseStatus { Solicitado, Aprobado, Rechazado, Pagado }

/// <summary>Gasto. Lo aprueba un Administrador y se paga en efectivo con la caja abierta.</summary>
public sealed class Expense : Entity, IAudited
{
    private Expense() { Number = Concept = Category = RequestedByName = ""; }

    public Expense(string number, string concept, string category, ExpenseArea area, decimal sharePct, decimal amount, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(amount > 0, "gasto.monto", "El monto debe ser mayor que cero.");
        Number = number; Concept = concept; Category = category; Area = area; Amount = Money.R2(amount);
        SharePct = area switch { ExpenseArea.Repuestos => 100, ExpenseArea.Taller => 0, _ => Math.Clamp(sharePct, 0, 100) };
        RequestedById = by.Id; RequestedByName = by.Name; RequestedAt = now; Status = ExpenseStatus.Solicitado;
    }

    public string Number { get; private set; }
    public string Concept { get; private set; }
    public string Category { get; private set; }
    public ExpenseArea Area { get; private set; }
    /// <summary>Porcentaje que le toca a Repuestos.</summary>
    public decimal SharePct { get; private set; }
    public decimal Amount { get; private set; }
    public ExpenseStatus Status { get; private set; }
    public Guid? RequestedById { get; private set; }
    public string RequestedByName { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public Stamp? Decided { get; private set; }
    public string? DecisionNote { get; private set; }
    public Stamp? Paid { get; private set; }
    public Guid? CashSessionId { get; private set; }

    public string AuditRef => Number;

    public void Decide(bool approve, Actor by, DateTimeOffset now, string? note)
    {
        Rule.Ensure(Status == ExpenseStatus.Solicitado, "gasto.decidido", $"El gasto {Number} ya se decidió.");
        Status = approve ? ExpenseStatus.Aprobado : ExpenseStatus.Rechazado;
        Decided = by.Now(now);
        DecisionNote = note;
    }

    public void Pay(CashSession session, Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == ExpenseStatus.Aprobado, "gasto.no_aprobado", "Solo se paga un gasto aprobado.");
        Rule.Ensure(session.IsOpen, "caja.cerrada", "Abre la caja para pagar.");
        Status = ExpenseStatus.Pagado;
        Paid = by.Now(now);
        CashSessionId = session.Id;
    }
}
