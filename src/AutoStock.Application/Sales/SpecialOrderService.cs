using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Cash;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Sales;

public sealed record SpecialOrderInput(Guid? ClientId, string Description, Guid? SupplierId, decimal Price, DateTimeOffset? Eta, string? Notes, PaymentInput? Deposit);
public sealed record SpecialOrderPaymentDto(PaymentMethod Method, decimal Amount, string? Reference, DateTimeOffset At, string By);
public sealed record SpecialOrderDto(Guid Id, string Number, Guid? ClientId, string? ClientName, string Description, Guid? SupplierId, decimal Price, decimal Deposit, decimal Balance,
    SpecialOrderStatus Status, DateTimeOffset? Eta, string? Notes, DateTimeOffset CreatedAt, string CreatedBy, DateTimeOffset? NotifiedAt, List<SpecialOrderPaymentDto> Payments);

/// <summary>Pedidos especiales. El abono es un cobro real en la Caja; menos del 50 % pide aprobación.</summary>
public sealed class SpecialOrderService(IAppDbContext db, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    public async Task<List<SpecialOrderDto>> ListAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        var rows = await db.SpecialOrders.AsNoTracking().Include(o => o.Payments).OrderByDescending(o => o.CreatedAt).Take(200).ToListAsync(ct);
        var ids = rows.Where(r => r.ClientId is not null).Select(r => r.ClientId!.Value).Distinct().ToList();
        var names = await db.Clients.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return [.. rows.Select(o => ToDto(o, o.ClientId is { } c ? names.GetValueOrDefault(c) : null))];
    }

    public Task<SpecialOrderDto> CreateAsync(SpecialOrderInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        Rule.Ensure(input.Price > 0, "pedido.precio", "El pedido necesita precio.");
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.Description), "pedido.descripcion", "Describe la pieza que se pide.");
        var rules = await db.RulesAsync(ct);
        var order = new SpecialOrder(await seq.NextAsync(Seq.Pedido, ct), input.ClientId, input.Description.Trim(), input.SupplierId, input.Price, input.Eta, input.Notes, me.Actor, clock.Now);
        if (input.Deposit is { Amount: > 0 } d)
        {
            Guard.Require(me, Permission.Caja);
            order.AddPayment(new SpecialOrderPayment(d.Method, d.Amount, d.Reference, (await OpenSessionAsync(ct)).Id, me.Actor, clock.Now));
        }
        order.Open(rules.SpecialOrderMinDepositPct);
        db.SpecialOrders.Add(order);
        if (order.Status == SpecialOrderStatus.PorAutorizar)
            db.RequestApproval(ApprovalKind.Pedido, order.Id, order.Number, $"Pedido {order.Number} con anticipo de B/. {order.Deposit:0.00} de {order.Price:0.00}", order.Price, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(order, null);
    }, ct);

    public Task<SpecialOrderDto> PayAsync(Guid id, PaymentInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Caja);
        var o = await LoadAsync(id, ct);
        o.AddPayment(new SpecialOrderPayment(input.Method, input.Amount, input.Reference, (await OpenSessionAsync(ct)).Id, me.Actor, clock.Now));
        await db.SaveChangesAsync(ct);
        return ToDto(o, null);
    }, ct);

    public Task<SpecialOrderDto> AdvanceAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var o = await LoadAsync(id, ct);
        o.Advance();
        await db.SaveChangesAsync(ct);
        return ToDto(o, null);
    }, ct);

    /// <summary>Avisar al cliente que llegó. En producción, por WhatsApp con la integración autorizada.</summary>
    public Task<SpecialOrderDto> NotifyAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var o = await LoadAsync(id, ct);
        o.Notify(me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return ToDto(o, null);
    }, ct);

    internal async Task<SpecialOrder> LoadAsync(Guid id, CancellationToken ct) =>
        await db.SpecialOrders.Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == id, ct) ?? throw Rule.NotFound("pedido", "No existe ese pedido.");

    private async Task<CashSession> OpenSessionAsync(CancellationToken ct) =>
        await db.CashSessions.FirstOrDefaultAsync(s => s.Status == CashSessionStatus.Abierta, ct)
        ?? throw new BusinessRuleException("caja.cerrada", "Abre la caja para recibir el abono.");

    private static SpecialOrderDto ToDto(SpecialOrder o, string? client) => new(o.Id, o.Number, o.ClientId, client, o.Description, o.SupplierId, o.Price, o.Deposit, o.Balance,
        o.Status, o.Eta, o.Notes, o.CreatedAt, o.CreatedByName, o.Notified?.At,
        [.. o.Payments.Select(p => new SpecialOrderPaymentDto(p.Method, p.Amount, p.Reference, p.At, p.ByName))]);
}
