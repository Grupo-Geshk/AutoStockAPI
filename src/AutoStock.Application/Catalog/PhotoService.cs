using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Catalog;

public sealed record PhotoDto(Guid Id, int Sort, int Size, string ByName, DateTimeOffset CreatedAt);
public sealed record PhotoFile(byte[] Data, string ContentType);

/// <summary>Fotos de los repuestos: subir, ordenar (la primera es la principal) y quitar.</summary>
public sealed class PhotoService(IAppDbContext db, IUnitOfWork uow, ICurrentUser me, IClock clock)
{
    public async Task<List<PhotoDto>> ListAsync(Guid productId, CancellationToken ct)
    {
        Guard.Require(me, Permission.Catalogo);
        return await db.ProductPhotos.AsNoTracking().Where(p => p.ProductId == productId).OrderBy(p => p.Sort).ThenBy(p => p.CreatedAt)
            .Select(p => new PhotoDto(p.Id, p.Sort, p.Size, p.ByName, p.CreatedAt)).ToListAsync(ct);
    }

    public Task<List<PhotoDto>> AddAsync(Guid productId, byte[] data, byte[]? thumb, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        Rule.Ensure(await db.Products.AnyAsync(p => p.Id == productId, ct), "foto.repuesto", "Ese repuesto no existe.");
        Rule.Ensure(data.Length > 0, "foto.vacia", "La imagen llegó vacía.");
        Rule.Ensure(data.Length <= ProductPhoto.MaxBytes, "foto.grande", "La imagen pesa más de 3 MB.");
        var type = ProductPhoto.Sniff(data) ?? throw Rule.Invalid("foto.formato", "Solo se aceptan imágenes JPG, PNG o WebP.");
        thumb = thumb is { Length: > 0 } t && t.Length <= ProductPhoto.MaxThumbBytes && ProductPhoto.Sniff(t) is not null ? t : null;
        var count = await db.ProductPhotos.CountAsync(p => p.ProductId == productId, ct);
        Rule.Ensure(count < ProductPhoto.MaxPerProduct, "foto.limite", $"Un repuesto lleva hasta {ProductPhoto.MaxPerProduct} fotos.");
        var sort = count == 0 ? 0 : await db.ProductPhotos.Where(p => p.ProductId == productId).MaxAsync(p => p.Sort, ct) + 1;
        db.ProductPhotos.Add(new ProductPhoto(productId, type, data, thumb is null ? type : ProductPhoto.Sniff(thumb)!, thumb ?? data, sort, me.Actor, clock.Now));
        await db.SaveChangesAsync(ct);
        return await ListAsync(productId, ct);
    }, ct);

    /// <summary>Esta foto pasa a ser la principal (la que se ve en listas y en la ficha).</summary>
    public Task<List<PhotoDto>> MakeMainAsync(Guid productId, Guid photoId, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        var all = await db.ProductPhotos.Where(p => p.ProductId == productId).OrderBy(p => p.Sort).ThenBy(p => p.CreatedAt).ToListAsync(ct);
        var main = all.FirstOrDefault(p => p.Id == photoId) ?? throw Rule.NotFound("foto", "Esa foto ya no existe.");
        var i = 1;
        main.Sort = 0;
        foreach (var p in all.Where(p => p != main)) p.Sort = i++;
        await db.SaveChangesAsync(ct);
        return await ListAsync(productId, ct);
    }, ct);

    public Task<List<PhotoDto>> RemoveAsync(Guid productId, Guid photoId, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.CrearPieza);
        var n = await db.ProductPhotos.Where(p => p.ProductId == productId && p.Id == photoId).ExecuteDeleteAsync(ct);
        Rule.Ensure(n > 0, "foto.no_existe", "Esa foto ya no existe.");
        return await ListAsync(productId, ct);
    }, ct);

    /// <summary>
    /// La imagen misma, sin sesión: se pide desde una etiqueta img. El id (uuid) no se puede adivinar
    /// y la foto de un repuesto no es un dato sensible.
    /// </summary>
    public async Task<PhotoFile?> FileAsync(Guid photoId, bool thumb, CancellationToken ct)
    {
        var q = db.ProductPhotos.IgnoreQueryFilters().AsNoTracking().Where(p => p.Id == photoId);
        return thumb
            ? await q.Select(p => new PhotoFile(p.Thumb, p.ThumbType)).FirstOrDefaultAsync(ct)
            : await q.Select(p => new PhotoFile(p.Data, p.ContentType)).FirstOrDefaultAsync(ct);
    }
}
