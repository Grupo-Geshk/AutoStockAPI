using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Approvals;

public sealed record DecideInput(bool Approve, string? Note);
public sealed record ApprovalDto(Guid Id, ApprovalKind Kind, Guid SubjectId, string SubjectRef, string Title, decimal? Amount, List<string> Flags, string RequestedBy,
    DateTimeOffset RequestedAt, ApprovalStatus Status, string? DecidedBy, DateTimeOffset? DecidedAt, string? Note, bool Mine, bool SelfApproved);

/// <summary>Bandeja de aprobaciones. Decidir aplica el cambio en el módulo dueño, en la misma transacción.</summary>
public sealed class ApprovalService(IAppDbContext db, InventoryService inventory, IUnitOfWork uow, ICurrentUser me, IClock clock)
{
    public async Task<List<ApprovalDto>> ListAsync(ApprovalStatus? status, CancellationToken ct)
    {
        Guard.Require(me, Permission.Aprobar);
        var q = db.Approvals.AsNoTracking().AsQueryable();
        q = status is { } st ? q.Where(a => a.Status == st) : q.Where(a => a.Status == ApprovalStatus.Pendiente);
        var rows = await q.OrderBy(a => a.RequestedAt).Take(300).ToListAsync(ct);
        return [.. rows.Select(ToDto)];
    }

    public async Task<int> PendingCountAsync(CancellationToken ct) =>
        me.Can(Permission.Aprobar) ? await db.Approvals.CountAsync(a => a.Status == ApprovalStatus.Pendiente, ct) : 0;

    /// <summary>Un Administrador puede decidir lo que él mismo pidió: queda quién pidió y quién decidió.</summary>
    public Task<ApprovalDto> DecideAsync(Guid id, DecideInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Aprobar);
        var a = await db.Approvals.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("aprobacion", "No existe esa solicitud.");
        var now = clock.Now;
        a.Decide(input.Approve, input.Note, me.Actor, now);
        var by = me.Actor;
        var note = input.Note;
        var ok = input.Approve;

        switch (a.Kind)
        {
            case ApprovalKind.Compra:
                (await db.PurchaseOrders.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now, note);
                break;
            case ApprovalKind.Gasto:
                (await db.Expenses.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now, note);
                break;
            case ApprovalKind.Ajuste:
                await inventory.DecideAdjustmentAsync(await db.Adjustments.FirstAsync(x => x.Id == a.SubjectId, ct), ok, note, ct);
                break;
            case ApprovalKind.Conteo:
                // Un conteo manda sus ajustes como un solo paquete
                foreach (var adj in await db.Adjustments.Where(x => x.CountId == a.SubjectId && x.Status == AdjustmentStatus.Pendiente).OrderBy(x => x.Number).ToListAsync(ct))
                    await inventory.DecideAdjustmentAsync(adj, ok, note, ct);
                break;
            case ApprovalKind.Precio:
            {
                var sale = await db.Sales.Include(s => s.Lines).FirstAsync(x => x.Id == a.SubjectId, ct);
                var ids = sale.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).ToList();
                var prices = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Price, ct);
                sale.DecidePrice(ok, by, now, prices, await db.ItbmsAsync(ct));
                break;
            }
            case ApprovalKind.Compat:
                (await db.Compatibilities.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now, note);
                break;
            case ApprovalKind.Taller:
                (await db.PartRequests.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now, note);
                break;
            case ApprovalKind.Nota:
                (await db.CreditNotes.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now);
                break;
            case ApprovalKind.Pedido:
                (await db.SpecialOrders.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now);
                break;
            case ApprovalKind.Caja:
                (await db.CashSessions.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now, note);
                break;
            case ApprovalKind.Deposito:
                (await db.CashMoves.FirstAsync(x => x.Id == a.SubjectId, ct)).Decide(ok, by, now, note);
                break;
        }

        if (a.SelfApproved)
            db.Log(me, now, "Aprobaciones", "autoaprobacion", nameof(ApprovalRequest), a.Id.ToString(), a.SubjectRef,
                $"{(ok ? "Aprobó" : "Rechazó")} su propia solicitud: {a.Title}.");
        await db.SaveChangesAsync(ct);
        return ToDto(a);
    }, ct);

    private ApprovalDto ToDto(ApprovalRequest a) => new(a.Id, a.Kind, a.SubjectId, a.SubjectRef, a.Title, a.Amount, a.Flags, a.RequestedByName, a.RequestedAt, a.Status,
        a.Decided?.ByName, a.Decided?.At, a.Note, a.RequestedById == me.UserId, a.SelfApproved);
}
