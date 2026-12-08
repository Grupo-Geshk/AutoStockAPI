using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Cash;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Cash;

public sealed record OpenCashInput(Dictionary<string, int> Count, string? Note);
public sealed record CashMoveInput(CashMoveType Type, PaymentMethod Method, decimal Amount, string Reason, string? Ref, Guid? CreditNoteId);
public sealed record CloseCashInput(Dictionary<string, int> CashCount, Dictionary<PaymentMethod, decimal> Counted, decimal Left, string? Note);
public sealed record ExpenseInput(string Concept, string Category, ExpenseArea Area, decimal SharePct, decimal Amount);

public sealed record LedgerItem(DateTimeOffset At, string Kind, string Label, PaymentMethod Method, decimal Amount, bool In, bool Verified, string? Ref, string By);
public sealed record CashSessionDto(Guid Id, string Number, CashSessionStatus Status, string OpenedBy, DateTimeOffset OpenedAt, decimal OpeningTotal, decimal? OpeningExpectedFrom,
    string? OpeningNote, Dictionary<PaymentMethod, decimal> Expected, Dictionary<PaymentMethod, decimal>? Counted, decimal? Difference, decimal? LeftInDrawer, decimal? Deposit,
    string? ClosedBy, DateTimeOffset? ClosedAt, string? CloseNote, CashReview? Review, string? ReviewedBy, string? ReviewNote, int PendingVerification, bool OverCap, List<LedgerItem> Ledger,
    List<CashMoveDto>? Moves = null);
public sealed record CashMoveDto(Guid Id, string Number, CashMoveType Type, PaymentMethod Method, decimal Amount, string Reason, string? Ref, string By, DateTimeOffset At, CashMoveStatus Status);
public sealed record ExpenseDto(Guid Id, string Number, string Concept, string Category, ExpenseArea Area, decimal SharePct, decimal Amount, ExpenseStatus Status,
    string RequestedBy, DateTimeOffset RequestedAt, string? DecidedBy, string? DecisionNote, DateTimeOffset? PaidAt);

/// <summary>
/// Caja del autorepuesto: apertura contada por denominación, cobros, movimientos y cierre con arqueo.
/// Lo esperado lo calcula el servidor. Los cobros del Taller se manejan en AutoClient, no aquí.
/// </summary>
public sealed class CashService(IAppDbContext db, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    public async Task<CashSessionDto?> CurrentAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Caja);
        var s = await db.CashSessions.AsNoTracking().FirstOrDefaultAsync(x => x.Status == CashSessionStatus.Abierta, ct);
        return s is null ? null : await ToDtoAsync(s, ct);
    }

    public async Task<List<CashSessionDto>> HistoryAsync(int take, CancellationToken ct)
    {
        Guard.Require(me, Permission.Caja);
        var rows = await db.CashSessions.AsNoTracking().OrderByDescending(s => s.OpenedAt).Take(Math.Clamp(take, 1, 60)).ToListAsync(ct);
        var list = new List<CashSessionDto>();
        foreach (var s in rows) list.Add(await ToDtoAsync(s, ct));
        return list;
    }

    /// <summary>Apertura con el fondo contado. Si no coincide con lo que se dejó en el último cierre, hay que explicarlo.</summary>
    public Task<CashSessionDto> OpenAsync(OpenCashInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        Rule.Ensure(!await db.CashSessions.AnyAsync(s => s.Status == CashSessionStatus.Abierta, ct), "caja.abierta", "Ya hay una caja abierta.");
        var total = Denominations.Total(input.Count);
        var last = await db.CashSessions.Where(s => s.Status == CashSessionStatus.Cerrada).OrderByDescending(s => s.OpenedAt).FirstOrDefaultAsync(ct);
        var expectedFrom = last?.LeftInDrawer;
        Rule.Ensure(expectedFrom is null || Math.Abs(expectedFrom.Value - total) < Money.Cent || !string.IsNullOrWhiteSpace(input.Note), "caja.apertura_explicar",
            $"En el último cierre quedaron B/. {expectedFrom:0.00} y se contaron B/. {total:0.00}: explica la diferencia.");
        var session = new CashSession(await seq.NextAsync(Seq.Caja, ct), total, Json.Write(input.Count), expectedFrom, input.Note, me.Actor, clock.Now);
        db.CashSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(session, ct);
    }, ct);

    public Task<CashMoveDto> AddMoveAsync(CashMoveInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        var session = await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Abierta, ct)
            ?? throw new BusinessRuleException("caja.cerrada", "Abre la caja primero.");
        Rule.Ensure(input.Reason.Trim().Length >= 3, "caja.motivo", "Escribe el motivo del movimiento.");
        CreditNote? note = null;
        if (input.Type == CashMoveType.Devolucion)
        {
            Rule.Ensure(input.CreditNoteId is not null, "caja.nota", "Una devolución en efectivo paga una nota de crédito aprobada.");
            note = await db.CreditNotes.FirstOrDefaultAsync(n => n.Id == input.CreditNoteId, ct) ?? throw Rule.NotFound("nota", "No existe esa nota de crédito.");
            Rule.Ensure(Math.Abs(note.Amount - input.Amount) < Money.Cent, "caja.nota_monto", $"La nota de crédito es por B/. {note.Amount:0.00}.");
        }
        var move = new CashMove(await seq.NextAsync(Seq.MovCaja, ct), session.Id, input.Type, input.Method, input.Amount, input.Reason.Trim(), input.Ref, me.Actor, clock.Now, note?.Id);
        db.CashMoves.Add(move);
        note?.Refund(move.Id, clock.Now);
        if (move.Type == CashMoveType.Retiro)
            db.RequestApproval(ApprovalKind.Deposito, move.Id, move.Number, $"Depósito de B/. {move.Amount:0.00} ({move.Reason})", move.Amount, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(move);
    }, ct);

    /// <summary>Cierre con arqueo. Lo esperado sale del servidor; una diferencia mayor al límite va a Aprobaciones.</summary>
    public Task<CashSessionDto> CloseAsync(CloseCashInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        var session = await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Abierta, ct)
            ?? throw new BusinessRuleException("caja.cerrada", "No hay una caja abierta.");
        var rules = await db.RulesAsync(ct);
        var (expected, _, _) = await ExpectedAsync(session, ct);
        var counted = Enum.GetValues<PaymentMethod>().ToDictionary(m => m, m => Money.R2(input.Counted.GetValueOrDefault(m)));
        if (input.CashCount.Count > 0) counted[PaymentMethod.Efectivo] = Denominations.Total(input.CashCount);
        var diff = Money.R2(counted.Sum(kv => kv.Value - expected.GetValueOrDefault(kv.Key)));
        session.Close(me.Actor, clock.Now, Json.Write(expected), Json.Write(counted), input.CashCount.Count > 0 ? Json.Write(input.CashCount) : null,
            diff, counted[PaymentMethod.Efectivo], input.Left, input.Note, rules.CashDiffLimit);
        if (session.Review == CashReview.PorAprobar)
            db.RequestApproval(ApprovalKind.Caja, session.Id, session.Number, $"Cierre {session.Number} con diferencia de B/. {diff:0.00}", diff, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(session, ct);
    }, ct);

    // ---- Gastos --------------------------------------------------------------------------------

    public async Task<List<ExpenseDto>> ExpensesAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Caja);
        return await db.Expenses.AsNoTracking().OrderByDescending(e => e.RequestedAt).Take(200)
            .Select(e => new ExpenseDto(e.Id, e.Number, e.Concept, e.Category, e.Area, e.SharePct, e.Amount, e.Status, e.RequestedByName, e.RequestedAt,
                e.Decided != null ? e.Decided.ByName : null, e.DecisionNote, e.Paid != null ? e.Paid.At : null)).ToListAsync(ct);
    }

    public Task<ExpenseDto> AddExpenseAsync(ExpenseInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        var e = new Expense(await seq.NextAsync(Seq.Gasto, ct), input.Concept.Trim(), input.Category, input.Area, input.SharePct, input.Amount, me.Actor, clock.Now);
        db.Expenses.Add(e);
        db.RequestApproval(ApprovalKind.Gasto, e.Id, e.Number, $"Gasto {e.Number} · {e.Concept}", e.Amount, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(e);
    }, ct);

    /// <summary>Se paga en efectivo desde la caja abierta.</summary>
    public Task<ExpenseDto> PayExpenseAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        var e = await db.Expenses.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("gasto", "No existe ese gasto.");
        var session = await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Abierta, ct)
            ?? throw new BusinessRuleException("caja.cerrada", "Abre la caja para pagar.");
        e.Pay(session, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(e);
    }, ct);

    // ---- Cálculo de lo esperado -------------------------------------------------------------

    private async Task<(Dictionary<PaymentMethod, decimal> Expected, List<LedgerItem> Ledger, int Pending)> ExpectedAsync(CashSession s, CancellationToken ct)
    {
        var ledger = new List<LedgerItem>();
        var sales = await db.Payments.AsNoTracking().Where(p => p.CashSessionId == s.Id && p.Rejected == null)
            .Join(db.Sales, p => p.DocumentId, d => d.Id, (p, d) => new { p, d.QuoteNumber, d.SaleNumber }).ToListAsync(ct);
        foreach (var x in sales)
            ledger.Add(new LedgerItem(x.p.ReceivedAt, "cobro", $"Cobro {x.SaleNumber ?? x.QuoteNumber}", x.p.Method, x.p.Amount, true, x.p.Verified, x.SaleNumber ?? x.QuoteNumber, x.p.ReceivedByName));
        var orders = await db.SpecialOrders.AsNoTracking().SelectMany(o => o.Payments.Where(p => p.CashSessionId == s.Id).Select(p => new { p, o.Number })).ToListAsync(ct);
        foreach (var x in orders)
            ledger.Add(new LedgerItem(x.p.At, "abono", $"Abono del pedido {x.Number}", x.p.Method, x.p.Amount, true, true, x.Number, x.p.ByName));
        foreach (var m in await db.CashMoves.AsNoTracking().Where(m => m.SessionId == s.Id).ToListAsync(ct))
            ledger.Add(new LedgerItem(m.At, m.Type.ToString().ToLowerInvariant(), m.Reason, m.Method, m.Amount, m.IsIn, true, m.Ref ?? m.Number, m.ByName));
        foreach (var e in await db.Expenses.AsNoTracking().Where(e => e.CashSessionId == s.Id).ToListAsync(ct))
            ledger.Add(new LedgerItem(e.Paid!.At, "gasto", $"Pago de gasto {e.Number} · {e.Concept}", PaymentMethod.Efectivo, e.Amount, false, true, e.Number, e.Paid.ByName));

        var expected = Enum.GetValues<PaymentMethod>().ToDictionary(m => m, _ => 0m);
        expected[PaymentMethod.Efectivo] = s.OpeningTotal;
        foreach (var i in ledger) expected[i.Method] += i.In ? i.Amount : -i.Amount;
        foreach (var k in expected.Keys.ToList()) expected[k] = Money.R2(expected[k]);
        return (expected, [.. ledger.OrderBy(i => i.At)], ledger.Count(i => !i.Verified));
    }

    private async Task<CashSessionDto> ToDtoAsync(CashSession s, CancellationToken ct)
    {
        var rules = await db.RulesAsync(ct);
        var (expected, ledger, pending) = s.IsOpen ? await ExpectedAsync(s, ct) : (Json.Read<Dictionary<PaymentMethod, decimal>>(s.ExpectedJson) ?? [], (await ExpectedAsync(s, ct)).Ledger, 0);
        return new CashSessionDto(s.Id, s.Number, s.Status, s.OpenedByName, s.OpenedAt, s.OpeningTotal, s.OpeningExpectedFrom, s.OpeningNote, expected,
            Json.Read<Dictionary<PaymentMethod, decimal>>(s.CountedJson), s.Difference, s.LeftInDrawer, s.Deposit, s.Closed?.ByName, s.Closed?.At, s.CloseNote,
            s.Review, s.Reviewed?.ByName, s.ReviewNote, pending, s.IsOpen && expected.GetValueOrDefault(PaymentMethod.Efectivo) > rules.CashCap, ledger,
            [.. (await db.CashMoves.AsNoTracking().Where(m => m.SessionId == s.Id).OrderBy(m => m.At).ToListAsync(ct)).Select(ToDto)]);
    }

    private static CashMoveDto ToDto(CashMove m) => new(m.Id, m.Number, m.Type, m.Method, m.Amount, m.Reason, m.Ref, m.ByName, m.At, m.Status);

    private static ExpenseDto ToDto(Expense e) => new(e.Id, e.Number, e.Concept, e.Category, e.Area, e.SharePct, e.Amount, e.Status, e.RequestedByName, e.RequestedAt,
        e.Decided?.ByName, e.DecisionNote, e.Paid?.At);
}
