using AutoStock.Domain.Common;

namespace AutoStock.Domain.Catalog;

/// <summary>
/// Foto de un repuesto. Se guarda en la base (Railway no tiene almacenamiento de archivos): la imagen
/// ya llega reducida desde el navegador, más una miniatura para listas. El id no cambia nunca, así que
/// el navegador la puede guardar en caché para siempre.
/// </summary>
public sealed class ProductPhoto : Entity
{
    public const int MaxPerProduct = 10;
    public const int MaxBytes = 3 * 1024 * 1024;
    public const int MaxThumbBytes = 300 * 1024;

    private ProductPhoto() { ContentType = ThumbType = ByName = ""; Data = Thumb = []; }

    public ProductPhoto(Guid productId, string contentType, byte[] data, string thumbType, byte[] thumb, int sort, Actor by, DateTimeOffset now)
    {
        ProductId = productId;
        ContentType = contentType;
        Data = data;
        ThumbType = thumbType;
        Thumb = thumb;
        Size = data.Length;
        Sort = sort;
        ById = by.Id;
        ByName = by.Name;
        CreatedAt = now;
    }

    public Guid ProductId { get; private set; }
    public string ContentType { get; private set; }
    public byte[] Data { get; private set; }
    public string ThumbType { get; private set; }
    public byte[] Thumb { get; private set; }
    public int Size { get; private set; }
    /// <summary>0 es la principal.</summary>
    public int Sort { get; set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>JPEG, PNG o WebP según los primeros bytes (no se confía en lo que dice el navegador).</summary>
    public static string? Sniff(ReadOnlySpan<byte> b) =>
        b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "image/png"
        : b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8) ? "image/webp"
        : null;
}
