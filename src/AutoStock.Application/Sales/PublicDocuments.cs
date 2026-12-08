using AutoStock.Application.Abstractions;
using AutoStock.Domain.Common;
using AutoStock.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Sales;

/// <summary>
/// Lo que ve el cliente (factura o cotización) con el formato de AutoClient. Solo lleva la llave de
/// cada pieza: nunca OEM, alternos, código de barras ni proveedor. Lo externo dice "POR PEDIDO".
/// </summary>
public sealed record ClientSheet(
    DocKind Kind, string Number, DateTimeOffset Date, DateTimeOffset? ValidUntil, string Status,
    SheetBusiness Business, SheetClient Client, string? Vehicle, List<SheetLine> Lines,
    decimal Gross, decimal Discount, decimal Tax, decimal ItbmsPct, decimal Total, string Seller, bool Credit, string Notes,
    string? FiscalCufe, string? FiscalQr);

public sealed record SheetBusiness(string TradeName, string Ruc, string? Dv, string Activity, string Address, string District, string Phone, string Currency);
public sealed record SheetClient(string Name, string? Doc, string? Address);
public sealed record SheetLine(string Code, decimal Qty, string Description, decimal Price, decimal Total);

public sealed class PublicDocuments(IAppDbContext db, IClock clock, ICurrentUser me, IPdfRenderer pdf, ITenantContext tenants)
{
    public async Task<ClientSheet> QuoteAsync(string token, bool preview, CancellationToken ct)
    {
        // El enlace no trae sesión: el documento dice de qué local es
        var doc = await db.Sales.IgnoreQueryFilters().Include(s => s.Lines).FirstOrDefaultAsync(s => s.ShareToken == token, ct)
            ?? throw Rule.NotFound("cotizacion", "Este enlace no existe o ya no está disponible.");
        tenants.Use(db.TenantOf(doc));
        await CountViewAsync(doc, DocKind.Cotizacion, preview, ct);
        return await BuildAsync(doc, DocKind.Cotizacion, ct);
    }

    public async Task<ClientSheet> InvoiceAsync(string token, bool preview, CancellationToken ct)
    {
        var inv = await db.Invoices.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Token == token, ct)
            ?? throw Rule.NotFound("factura", "Este enlace no existe o ya no está disponible.");
        tenants.Use(db.TenantOf(inv));
        var doc = await db.Sales.Include(s => s.Lines).Include(s => s.Invoice).FirstAsync(s => s.Id == inv.DocumentId, ct);
        await CountViewAsync(doc, DocKind.Factura, preview, ct);
        return await BuildAsync(doc, DocKind.Factura, ct);
    }

    public byte[] Pdf(ClientSheet sheet) => pdf.RenderClientSheet(sheet);

    /// <summary>La vista previa del local no cuenta como abierta por el cliente.</summary>
    private async Task CountViewAsync(SalesDocument doc, DocKind kind, bool preview, CancellationToken ct)
    {
        if (preview && me.UserId is not null) return;
        db.DocumentViews.Add(new DocumentView(doc.Id, kind, clock.Now));
        await db.SaveChangesAsync(ct);
    }

    internal async Task<ClientSheet> BuildAsync(SalesDocument doc, DocKind kind, CancellationToken ct)
    {
        var shop = await db.Business.AsNoTracking().SingleAsync(ct);
        var billing = await db.Billing.AsNoTracking().SingleAsync(ct);
        var client = doc.ClientId is { } cid ? await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cid, ct) : null;
        var ids = doc.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).ToList();
        var keys = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Key, ct);
        var isInvoice = kind == DocKind.Factura;

        var lines = doc.Lines.OrderBy(l => l.LineNo).Select(l => new SheetLine(
            l.ProductId is { } pid ? keys.GetValueOrDefault(pid, "") : "POR PEDIDO", l.Qty, l.Description, l.Price, l.LineTotal)).ToList();

        var notes = isInvoice
            ? billing.Footer
            : $"Precio válido hasta el {doc.ValidUntil:dd/MM/yyyy}, sujeto a existencia. Esta cotización no es una factura. Las piezas por pedido se confirman al aprobarla.";

        return new ClientSheet(kind, isInvoice ? doc.Invoice!.Number : doc.QuoteNumber, isInvoice ? doc.Invoice!.IssuedAt : doc.SentAt ?? doc.CreatedAt,
            isInvoice ? null : doc.ValidUntil, doc.Status.ToString(),
            new SheetBusiness(shop.TradeName, billing.Ruc, billing.Dv, shop.Activity, shop.Address, shop.District, shop.Phone, billing.Currency),
            new SheetClient(client?.Name ?? "Cliente de mostrador", client?.Doc is { } d ? $"{d}{(client.Dv is { } dv ? $" DV {dv}" : "")}" : null, client?.Address.ToString()),
            doc.Vehicle, lines, doc.Gross, doc.Discount, doc.Tax, billing.ItbmsRate * 100, doc.Total, doc.SellerName, false, notes,
            isInvoice ? doc.Invoice!.Cufe : null, isInvoice ? doc.Invoice!.QrUrl : null);
    }
}
