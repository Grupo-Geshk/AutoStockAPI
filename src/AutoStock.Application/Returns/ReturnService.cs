using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Returns;

public sealed record AddReturnInput(Guid SaleId, Guid ProductId, decimal Qty, ReturnKind Kind, string Reason, List<string>? UnitCodes);
public sealed record ResolveClientInput(ClientResolution How, string? Note);
public sealed record VerifyReturnInput(FaultCause Cause, bool Works, ReturnOutcome Outcome, string? Note, string? Location, PackState? Pack, Guid? SupplierId);
public sealed record CreditRequestInput(string Reason);
public sealed record ClaimInput(Guid ProductId, decimal Qty, List<string>? UnitCodes, Guid? SupplierId, string Reason);
public sealed record ClaimAnswerInput(ClaimAnswer Answer, string? Note, string? Location);

public sealed record CreditDto(Guid Id, string Number, decimal Amount, CreditStatus Status, string Reason, string RequestedBy, string? DecidedBy, DateTimeOffset? RefundedAt);
public sealed record ReturnDto(Guid Id, string Number, string? SaleRef, Guid? ClientId, Guid ProductId, string? ProductKey, decimal Qty, decimal Price, ReturnKind Kind, string Reason,
    ReturnStatus Status, List<string> UnitCodes, DateTimeOffset ReceivedAt, string ReceivedBy, ClientResolution? Resolution, string? ResolutionNote,
    FaultCause? Cause, bool? Works, ReturnOutcome? Outcome, string? VerificationNote, string? VerifiedBy, Guid? ClaimId, CreditDto? Credit);
public sealed record ClaimDto(Guid Id, string Number, Guid? ReturnId, Guid ProductId, string? ProductKey, decimal Qty, List<string> UnitCodes, Guid? SupplierId, string Reason,
    ClaimStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? SentAt, DateTimeOffset? AnsweredAt, string? AnswerNote);

/// <summary>Devoluciones del cliente, notas de crédito y garantías con el proveedor.</summary>
public sealed class ReturnService(IAppDbContext db, StockEngine stock, InventoryService inventory, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    public async Task<List<ReturnDto>> ListAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        var rows = await db.Returns.AsNoTracking().OrderByDescending(r => r.ReceivedAt).Take(200).ToListAsync(ct);
        return await ToDtosAsync(rows, ct);
    }

    public async Task<ReturnDto> GetAsync(Guid id, CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        var r = await db.Returns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("devolucion", "No existe esa devolución.");
        return (await ToDtosAsync([r], ct))[0];
    }

    /// <summary>Todo lo devuelto entra a Cuarentena. Si se eligió la unidad exacta, vuelve a su propio grupo.</summary>
    public Task<ReturnDto> AddAsync(AddReturnInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        Rule.Ensure(input.Reason.Trim().Length >= 5, "devolucion.motivo", "Explica el motivo de la devolución.");
        var sale = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == input.SaleId, ct) ?? throw Rule.NotFound("venta", "No existe esa venta.");
        Rule.Ensure(sale.Status == SaleStatus.Facturada, "devolucion.venta", "Solo se devuelve lo que se vendió y entregó.");
        var line = sale.Lines.FirstOrDefault(l => l.ProductId == input.ProductId) ?? throw Rule.Invalid("devolucion.pieza", "Esa pieza no está en la venta.");
        var already = await db.Returns.Where(r => r.DocumentId == sale.Id && r.ProductId == input.ProductId).SumAsync(r => r.Qty, ct);
        Rule.Ensure(already + input.Qty <= line.Qty, "devolucion.cantidad", $"Se vendieron {line.Qty:0.###} y ya se devolvieron {already:0.###}.");

        var s = await stock.LoadAsync(input.ProductId, ct);
        var r = new Return(await seq.NextAsync(Seq.Devolucion, ct), sale.Id, sale.SaleNumber, sale.ClientId, input.ProductId, input.Qty, line.Price, input.Kind,
            input.Reason.Trim(), input.UnitCodes ?? [], me.Actor, clock.Now);
        var soldFrom = Json.Read<List<Pick>>(line.PicksJson)?.FirstOrDefault()?.LotId;
        await stock.PutBackAsync(s, input.Qty, Locations.DefaultFor(null, ZoneCode.C), LotOrigin.Devolucion, me.Actor, $"{r.Number} · {sale.SaleNumber}", null,
            MovementType.Devolucion, ct, input.UnitCodes, soldFrom);
        db.Returns.Add(r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(r.Id, ct);
    }, ct);

    /// <summary>Paso 2: qué se le da al cliente (nota de crédito, cambio por otra igual o no procede).</summary>
    public Task<ReturnDto> ResolveClientAsync(Guid id, ResolveClientInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var r = await LoadAsync(id, ct);
        var s = await stock.LoadAsync(r.ProductId, ct);
        var reference = $"{r.Number} · {r.SaleRef}";
        List<string>? exchange = null;
        if (input.How == ClientResolution.Nota)
        {
            await RequestCreditInternalAsync(r, input.Note ?? "Devolución del cliente", ct);
        }
        else if (input.How == ClientResolution.Cambio)
        {
            // Se le entrega otra igual de la zona Principal (lo que llegó primero)
            Rule.Ensure(s.AvailableCounter >= r.Qty, "stock.insuficiente", "No hay otra unidad disponible para el cambio.");
            var picks = stock.Resolve(s, r.Qty, null, ZoneCode.A);
            stock.TakeOut(s, picks, MovementType.CambioAlCliente, UnitStatus.Vendida, me.Actor, reference, null);
            exchange = [.. picks.SelectMany(p => p.Units)];
        }
        else
        {
            // No procede: la misma pieza vuelve al cliente y se cierra
            var picks = r.UnitCodes.Count > 0
                ? s.Units.Where(u => r.UnitCodes.Contains(u.Code) && u.Zone == ZoneCode.C)
                    .Select(u => { var lot = s.Lots.First(l => l.Id == u.LotId); return new Pick(lot.Id, lot.Number, u.Location!, 1, [u.Code]); }).ToList()
                : stock.Resolve(s, r.Qty, null, ZoneCode.C);
            stock.TakeOut(s, picks, MovementType.RegresaAlCliente, UnitStatus.Vendida, me.Actor, reference, input.Note);
        }
        r.ResolveWithClient(input.How, input.Note, me.Actor, clock.Now, exchange);
        await db.SaveChangesAsync(ct);
        return await GetAsync(r.Id, ct);
    }, ct);

    /// <summary>Paso 3: verificación interna. Garantía al proveedor, reintegro a la venta o baja.</summary>
    public Task<ReturnDto> VerifyAsync(Guid id, VerifyReturnInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var r = await LoadAsync(id, ct);
        Rule.Ensure(r.Status == ReturnStatus.PorVerificar, "devolucion.no_por_verificar", "Esta devolución no está por verificar.");
        var s = await stock.LoadAsync(r.ProductId, ct);
        Guid? claimId = null;
        var inQuarantine = r.UnitCodes.Count > 0
            ? s.Units.Where(u => r.UnitCodes.Contains(u.Code) && u.Zone == ZoneCode.C)
                .Select(u => { var lot = s.Lots.First(l => l.Id == u.LotId); return new Pick(lot.Id, lot.Number, u.Location!, 1, [u.Code]); }).ToList()
            : stock.Resolve(s, r.Qty, null, ZoneCode.C);

        switch (input.Outcome)
        {
            case ReturnOutcome.Garantia:
            {
                var supplierId = input.SupplierId ?? await SupplierOfAsync(inQuarantine, ct);
                var claim = new SupplierClaim(await seq.NextAsync(Seq.Garantia, ct), r.ProductId, r.Qty, r.UnitCodes, supplierId, $"Garantía {r.Number}: {input.Note ?? r.Reason}", r.Id, me.Actor, clock.Now);
                db.SupplierClaims.Add(claim);
                foreach (var u in s.Units.Where(u => r.UnitCodes.Contains(u.Code)))
                {
                    u.Claim($"Garantía {r.Number}: {r.Reason}", clock.Now);
                    db.UnitEvents.Add(new UnitEvent(u.Id, "Reclamo al proveedor", me.Actor, clock.Now, claim.Number));
                }
                claimId = claim.Id;
                break;
            }
            case ReturnOutcome.Reintegrar:
            {
                Rule.Ensure(input.Works, "devolucion.no_sirve", "Solo se reintegra una pieza que sirve.");
                var to = input.Location is { } loc && loc.StartsWith("A-", StringComparison.OrdinalIgnoreCase) ? loc.ToUpperInvariant() : Locations.DefaultFor(s.Product.Location, ZoneCode.A);
                stock.Move(s, inQuarantine, to, me.Actor, r.Number, $"Verificación de {r.Number}: sirve, se reintegra al stock");
                if (input.Pack is { } pack)
                    foreach (var u in s.Units.Where(u => r.UnitCodes.Contains(u.Code))) u.SetPack(pack);
                break;
            }
            case ReturnOutcome.Baja:
            {
                // La verificación ya la hace Administración: la baja queda aprobada y registrada como ajuste
                Guard.Require(me, Permission.Aprobar);
                var system = s.OnHand(ZoneCode.C);
                var adj = await inventory.NewAdjustmentAsync(s, ZoneCode.C, null, Math.Max(0, system - r.Qty), $"Baja por devolución {r.Number}: {input.Note ?? "no sirve"}",
                    CountCause.Baja, null, null, r.Id, ct);
                adj.Decide(true, me.Actor, clock.Now, "Baja decidida en la verificación de la devolución");
                stock.TakeOut(s, inQuarantine, MovementType.Ajuste, UnitStatus.Baja, me.Actor, $"{r.Number} · {adj.Number}", adj.Reason, negative: true);
                break;
            }
        }
        r.Verify(input.Cause, input.Works, input.Outcome, input.Note, me.Actor, clock.Now, claimId);
        await db.SaveChangesAsync(ct);
        return await GetAsync(r.Id, ct);
    }, ct);

    public Task<ReturnDto> RequestCreditAsync(Guid id, CreditRequestInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var r = await LoadAsync(id, ct);
        await RequestCreditInternalAsync(r, input.Reason, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(r.Id, ct);
    }, ct);

    private async Task RequestCreditInternalAsync(Return r, string reason, CancellationToken ct)
    {
        Rule.Ensure(!await db.CreditNotes.AnyAsync(c => c.ReturnId == r.Id && c.Status != CreditStatus.Rechazada, ct), "nota.existe", "Esta devolución ya tiene nota de crédito.");
        var amount = r.CreditAmount(await db.ItbmsAsync(ct));
        var note = new CreditNote(await seq.NextAsync(Seq.Nota, ct), r.Id, amount, reason, me.Actor, clock.Now);
        db.CreditNotes.Add(note);
        db.RequestApproval(ApprovalKind.Nota, note.Id, note.Number, $"Nota de crédito {note.Number} por {r.Number}", amount, me.Actor, clock.Now);
    }

    // ---- Garantías con el proveedor -----------------------------------------------------------

    public async Task<List<ClaimDto>> ClaimsAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var rows = await db.SupplierClaims.AsNoTracking().OrderByDescending(c => c.CreatedAt).Take(200)
            .Join(db.Products, c => c.ProductId, p => p.Id, (c, p) => new { c, p.Key }).ToListAsync(ct);
        return [.. rows.Select(x => ToDto(x.c, x.Key))];
    }

    public Task<ClaimDto> AddClaimAsync(ClaimInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == input.ProductId, ct) ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        p.EnsureQty(input.Qty);
        var claim = new SupplierClaim(await seq.NextAsync(Seq.Garantia, ct), p.Id, input.Qty, input.UnitCodes ?? [], input.SupplierId, input.Reason, null, me.Actor, clock.Now);
        db.SupplierClaims.Add(claim);
        await db.SaveChangesAsync(ct);
        return ToDto(claim, p.Key);
    }, ct);

    /// <summary>Se envía al proveedor: sale de Cuarentena.</summary>
    public Task<ClaimDto> SendClaimAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var c = await db.SupplierClaims.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("garantia", "No existe esa garantía.");
        var s = await stock.LoadAsync(c.ProductId, ct);
        var picks = c.UnitCodes.Count > 0
            ? s.Units.Where(u => c.UnitCodes.Contains(u.Code) && u.Zone == ZoneCode.C)
                .Select(u => { var lot = s.Lots.First(l => l.Id == u.LotId); return new Pick(lot.Id, lot.Number, u.Location!, 1, [u.Code]); }).ToList()
            : stock.Resolve(s, c.Qty, null, ZoneCode.C);
        Rule.Ensure(picks.Sum(p => p.Qty) == c.Qty, "garantia.cuarentena", "Las piezas de la garantía tienen que estar en Cuarentena.");
        c.MarkSent(me.Actor, clock.Now);
        stock.TakeOut(s, picks, MovementType.EnvioProveedor, UnitStatus.Proveedor, me.Actor, c.Number, c.Reason);
        await db.SaveChangesAsync(ct);
        return ToDto(c, s.Product.Key);
    }, ct);

    /// <summary>Respuesta del proveedor. Si repone, entra un grupo nuevo a la venta.</summary>
    public Task<ClaimDto> AnswerClaimAsync(Guid id, ClaimAnswerInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var c = await db.SupplierClaims.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("garantia", "No existe esa garantía.");
        c.Answer(input.Answer, input.Note, me.Actor, clock.Now);
        var s = await stock.LoadAsync(c.ProductId, ct);
        if (input.Answer == ClaimAnswer.Repuso)
        {
            var to = input.Location is { } loc && Locations.IsValid(loc) ? loc.ToUpperInvariant() : Locations.DefaultFor(s.Product.Location, ZoneCode.A);
            await stock.ReceiveAsync(s, c.Qty, to, LotOrigin.Garantia, s.Product.Cost, me.Actor, c.Number, "Reposición de garantía del proveedor", ct, supplierId: c.SupplierId);
        }
        if (c.ReturnId is { } rid)
            (await db.Returns.FirstAsync(r => r.Id == rid, ct)).CloseFromClaim();
        await db.SaveChangesAsync(ct);
        return ToDto(c, s.Product.Key);
    }, ct);

    // ---- Apoyo ------------------------------------------------------------------------------

    private async Task<Return> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Returns.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw Rule.NotFound("devolucion", "No existe esa devolución.");

    private async Task<Guid?> SupplierOfAsync(List<Pick> picks, CancellationToken ct)
    {
        var lotId = picks.FirstOrDefault()?.LotId;
        return lotId is null ? null : await db.Lots.Where(l => l.Id == lotId).Select(l => l.SupplierId).FirstOrDefaultAsync(ct);
    }

    private async Task<List<ReturnDto>> ToDtosAsync(List<Return> rows, CancellationToken ct)
    {
        var pids = rows.Select(r => r.ProductId).Distinct().ToList();
        var keys = await db.Products.AsNoTracking().Where(p => pids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Key, ct);
        var rids = rows.Select(r => r.Id).ToList();
        var credits = await db.CreditNotes.AsNoTracking().Where(c => rids.Contains(c.ReturnId)).OrderBy(c => c.RequestedAt).ToListAsync(ct);
        return [.. rows.Select(r =>
        {
            var c = credits.LastOrDefault(x => x.ReturnId == r.Id);
            return new ReturnDto(r.Id, r.Number, r.SaleRef, r.ClientId, r.ProductId, keys.GetValueOrDefault(r.ProductId), r.Qty, r.Price, r.Kind, r.Reason, r.Status,
                r.UnitCodes, r.ReceivedAt, r.ReceivedByName, r.Resolution, r.ResolutionNote, r.Cause, r.Works, r.Outcome, r.VerificationNote, r.VerifiedStamp?.ByName, r.ClaimId,
                c is null ? null : new CreditDto(c.Id, c.Number, c.Amount, c.Status, c.Reason, c.RequestedByName, c.Decided?.ByName, c.RefundedAt));
        })];
    }

    private static ClaimDto ToDto(SupplierClaim c, string? key) => new(c.Id, c.Number, c.ReturnId, c.ProductId, key, c.Qty, c.UnitCodes, c.SupplierId, c.Reason, c.Status,
        c.CreatedAt, c.Sent?.At, c.Answered?.At, c.AnswerNote);
}
