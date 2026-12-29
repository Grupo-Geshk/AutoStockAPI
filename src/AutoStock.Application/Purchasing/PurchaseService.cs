using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Purchasing;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Purchasing;

public sealed record SupplierInput(string Name, string? Contact, string? Phone, string? Email, string? City, int LeadDays, string? Terms, decimal Rating, bool IsActive, List<string>? Categories);
public sealed record SupplierDto(Guid Id, string Code, string Name, string? Contact, string? Phone, string? Email, string? City, int LeadDays, string? Terms, decimal Rating, bool IsActive, List<string> Categories);
public sealed record PurchaseLineInput(Guid ProductId, decimal Qty, decimal Price, int? PackSize);
public sealed record PurchaseInput(Guid SupplierId, string? Reason, List<PurchaseLineInput> Lines);
public sealed record ReceiveLineInput(Guid ProductId, decimal Qty, decimal Damaged, string? Location);
public sealed record ReceiveInput(List<ReceiveLineInput> Lines, string? DeliveredBy, string? SupplierInvoice);
public sealed record PurchaseLineDto(Guid ProductId, string? Key, string? Name, decimal Qty, decimal? Price, decimal Received, decimal Pending, int? PackSize);
public sealed record PurchaseDto(Guid Id, string Number, Guid SupplierId, string? SupplierName, PurchaseStatus Status, string? Reason, string RequestedBy, DateTimeOffset CreatedAt,
    string? DecidedBy, string? DecisionNote, DateTimeOffset? SentAt, decimal? Total, List<PurchaseLineDto> Lines);

/// <summary>Proveedores, órdenes de compra y recepción (lo bueno a la zona elegida, lo dañado a Cuarentena).</summary>
public sealed class PurchaseService(IAppDbContext db, StockEngine stock, IUnitOfWork uow, ISequenceService seq, ICurrentUser me, IClock clock)
{
    // ---- Proveedores --------------------------------------------------------------------------

    public async Task<List<SupplierDto>> SuppliersAsync(CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        return await db.Suppliers.AsNoTracking().OrderBy(s => s.Name)
            .Select(s => new SupplierDto(s.Id, s.Code, s.Name, s.Contact, s.Phone, s.Email, s.City, s.LeadDays, s.Terms, s.Rating, s.IsActive, s.Categories)).ToListAsync(ct);
    }

    public Task<SupplierDto> SaveSupplierAsync(Guid? id, SupplierInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Comprar);
        Rule.Ensure(!string.IsNullOrWhiteSpace(input.Name), "proveedor.nombre", "El proveedor necesita nombre.");
        var s = id is { } sid
            ? await db.Suppliers.FirstOrDefaultAsync(x => x.Id == sid, ct) ?? throw Rule.NotFound("proveedor", "No existe ese proveedor.")
            : new Supplier(await seq.NextAsync(Seq.Proveedor, ct), input.Name);
        s.Name = input.Name.Trim(); s.Contact = input.Contact; s.Phone = input.Phone; s.Email = input.Email; s.City = input.City;
        s.LeadDays = input.LeadDays; s.Terms = input.Terms; s.Rating = input.Rating; s.IsActive = input.IsActive; s.Categories = input.Categories ?? [];
        if (id is null) db.Suppliers.Add(s);
        await db.SaveChangesAsync(ct);
        return new SupplierDto(s.Id, s.Code, s.Name, s.Contact, s.Phone, s.Email, s.City, s.LeadDays, s.Terms, s.Rating, s.IsActive, s.Categories);
    }, ct);

    // ---- Órdenes de compra --------------------------------------------------------------------

    public async Task<List<PurchaseDto>> ListAsync(PurchaseStatus? status, CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var q = db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).AsQueryable();
        if (status is { } st) q = q.Where(p => p.Status == st);
        var rows = await q.OrderByDescending(p => p.CreatedAt).Take(200).ToListAsync(ct);
        return await ToDtosAsync(rows, ct);
    }

    public async Task<PurchaseDto> GetAsync(Guid id, CancellationToken ct)
    {
        Guard.Require(me, Permission.Bodega);
        var po = await db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw Rule.NotFound("compra", "No existe esa orden.");
        return (await ToDtosAsync([po], ct))[0];
    }

    /// <summary>Toda compra va a Aprobaciones (cualquier monto). El Administrador puede aprobar la suya.</summary>
    public Task<PurchaseDto> CreateAsync(PurchaseInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Comprar);
        Rule.Ensure(input.Lines.Count > 0, "compra.vacia", "La orden necesita al menos una pieza.");
        Rule.Ensure(await db.Suppliers.AnyAsync(s => s.Id == input.SupplierId, ct), "proveedor.no_existe", "No existe ese proveedor.");
        var po = new PurchaseOrder(await seq.NextAsync(Seq.Compra, ct), input.SupplierId, input.Reason, me.Actor, clock.Now);
        var ids = input.Lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        foreach (var l in input.Lines)
        {
            var p = products.GetValueOrDefault(l.ProductId) ?? throw Rule.NotFound("pieza", "Una de las piezas no existe.");
            p.EnsureQty(l.Qty);
            po.AddLine(l.ProductId, l.Qty, Money.R2(l.Price), l.PackSize);
        }
        db.PurchaseOrders.Add(po);
        db.RequestApproval(ApprovalKind.Compra, po.Id, po.Number, $"Orden {po.Number}", po.Total, me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await GetAsync(po.Id, ct);
    }, ct);

    public Task<PurchaseDto> SendAsync(Guid id, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Comprar);
        var po = await LoadAsync(id, ct);
        po.MarkSent(me.Actor, clock.Now);
        await db.SaveChangesAsync(ct);
        return await GetAsync(po.Id, ct);
    }, ct);

    /// <summary>Recepción: cada pieza forma su grupo; lo dañado entra a Cuarentena para reclamo. El costo de la ficha pasa a ser el de esta compra.</summary>
    public Task<PurchaseDto> ReceiveAsync(Guid id, ReceiveInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Bodega);
        var po = await LoadAsync(id, ct);
        Rule.Ensure(po.Status is PurchaseStatus.Enviada or PurchaseStatus.Parcial, "compra.no_enviada", "Solo se recibe una orden enviada al proveedor.");
        await stock.LockAsync(input.Lines.Select(l => l.ProductId), ct);
        foreach (var l in input.Lines.Where(l => l.Qty + l.Damaged > 0))
        {
            var line = po.Lines.FirstOrDefault(x => x.ProductId == l.ProductId) ?? throw Rule.Invalid("compra.pieza", "Una de las piezas no está en la orden.");
            Rule.Ensure(l.Qty >= 0 && l.Damaged >= 0, "compra.cantidad", "Las cantidades no pueden ser negativas.");
            Rule.Ensure(line.Received + l.Qty + l.Damaged <= line.Qty, "compra.excede", "No se puede recibir más de lo pedido.");
            var s = await stock.LoadAsync(l.ProductId, ct, lockRow: false);
            Lot? lot = null;
            if (l.Qty > 0)
            {
                var code = await stock.PlaceAsync(l.Location, s.Product.Location, ZoneCode.A, ct, anyKind: true);
                lot = await stock.ReceiveAsync(s, l.Qty, code, LotOrigin.Compra, line.Price, me.Actor, po.Number, null, ct, purchaseOrderId: po.Id, supplierId: po.SupplierId);
            }
            if (l.Damaged > 0)
            {
                lot = await stock.ReceiveAsync(s, l.Damaged, await stock.PlaceAsync(null, null, ZoneCode.C, ct), LotOrigin.Compra, line.Price, me.Actor, po.Number,
                    "Llegó dañada: a Cuarentena para reclamo", ct, into: lot, purchaseOrderId: po.Id, supplierId: po.SupplierId);
            }
            if (lot is not null)
            {
                lot.DeliveredBy = input.DeliveredBy;
                lot.SupplierInvoice = input.SupplierInvoice;
                lot.PackSize = line.PackSize;
            }
            s.Product.Cost = line.Price;
            po.Receive(l.ProductId, l.Qty + l.Damaged);
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(po.Id, ct);
    }, ct);

    private async Task<PurchaseOrder> LoadAsync(Guid id, CancellationToken ct) =>
        await db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw Rule.NotFound("compra", "No existe esa orden.");

    private async Task<List<PurchaseDto>> ToDtosAsync(List<PurchaseOrder> rows, CancellationToken ct)
    {
        var costs = me.Can(Permission.VerCostos);
        var pids = rows.SelectMany(r => r.Lines.Select(l => l.ProductId)).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => pids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => new { p.Key, p.Name }, ct);
        var sids = rows.Select(r => r.SupplierId).Distinct().ToList();
        var suppliers = await db.Suppliers.AsNoTracking().Where(s => sids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        return [.. rows.Select(po => new PurchaseDto(po.Id, po.Number, po.SupplierId, suppliers.GetValueOrDefault(po.SupplierId), po.Status, po.Reason, po.RequestedByName, po.CreatedAt,
            po.Decided?.ByName, po.DecisionNote, po.Sent?.At, costs ? po.Total : null,
            [.. po.Lines.Select(l => new PurchaseLineDto(l.ProductId, products.GetValueOrDefault(l.ProductId)?.Key, products.GetValueOrDefault(l.ProductId)?.Name,
                l.Qty, costs ? l.Price : null, l.Received, l.Pending, l.PackSize))]))];
    }
}
