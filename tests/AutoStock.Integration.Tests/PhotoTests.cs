using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AutoStock.Application.Catalog;
using AutoStock.Application.Common;
using AutoStock.Domain.Identity;

namespace AutoStock.Integration.Tests;

/// <summary>Fotos de los repuestos: se suben, se ven sin sesión, se ordenan y se quitan.</summary>
[Collection("api")]
public sealed class PhotoTests(ApiFixture api)
{
    // Basta con la firma del formato: el servidor no decodifica la imagen
    private static byte[] Jpeg(int size = 2000) { var b = new byte[size]; b[0] = 0xFF; b[1] = 0xD8; b[2] = 0xFF; Random.Shared.NextBytes(b.AsSpan(3)); return b; }
    private static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private static async Task<(HttpStatusCode Status, string Body)> Upload(HttpClient http, Guid product, byte[] file, byte[]? thumb = null)
    {
        using var form = new MultipartFormDataContent();
        var f = new ByteArrayContent(file);
        f.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(f, "file", "foto.jpg");
        if (thumb is not null) form.Add(new ByteArrayContent(thumb), "thumb", "mini.png");
        using var res = await http.PostAsync($"/api/catalog/products/{product}/photos", form);
        return (res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sube_muestra_ordena_y_quita_fotos()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Fotos");
        var t = Guid.NewGuid().ToString("N")[..6];
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", new ProductInput($"Bujía {t}", "Marca", false, "motor", null, "Unidad", null, null, 2, 5, 0, false, false,
            null, "A-01-1", JsonDocument.Parse("{}").RootElement, null, null, null));

        var first = Jpeg();
        var (status, body) = await Upload(admin, p.Id, first, Png());
        Assert.True(status == HttpStatusCode.OK, body);
        (status, body) = await Upload(admin, p.Id, Jpeg());
        Assert.True(status == HttpStatusCode.OK, body);
        var list = JsonSerializer.Deserialize<List<PhotoDto>>(body, Json.Options)!;
        Assert.Equal(2, list.Count);

        // La ficha trae las fotos, la principal primero
        var dto = await admin.GetOk<ProductDto>($"/api/catalog/products/{p.Id}");
        Assert.Equal(list.Select(x => x.Id), dto.Photos!);
        var full = await admin.GetOk<List<ProductDto>>("/api/catalog/products/full");
        Assert.Equal(list.Select(x => x.Id), full.Single(x => x.Id == p.Id).Photos!);

        // Se ven sin sesión, con su tipo y caché larga; la miniatura es la que se mandó
        using var anon = api.Factory.CreateClient();
        using (var img = await anon.GetAsync($"/api/photos/{list[0].Id}"))
        {
            Assert.Equal(HttpStatusCode.OK, img.StatusCode);
            Assert.Equal("image/jpeg", img.Content.Headers.ContentType?.MediaType);
            Assert.Equal(first, await img.Content.ReadAsByteArrayAsync());
            Assert.Contains("immutable", img.Headers.CacheControl?.ToString());
        }
        using (var mini = await anon.GetAsync($"/api/photos/{list[0].Id}?size=thumb"))
            Assert.Equal("image/png", mini.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/photos/{Guid.NewGuid()}")).StatusCode);

        // La segunda pasa a ser la principal
        using (var res = await admin.PutAsync($"/api/catalog/products/{p.Id}/photos/{list[1].Id}/main", null))
        {
            var after = JsonSerializer.Deserialize<List<PhotoDto>>(await res.Content.ReadAsStringAsync(), Json.Options)!;
            Assert.Equal(list[1].Id, after[0].Id);
        }

        // Lo que no es imagen no entra
        (status, _) = await Upload(admin, p.Id, "hola, no soy una foto"u8.ToArray());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);

        // Quitar
        using (var res = await admin.DeleteAsync($"/api/catalog/products/{p.Id}/photos/{list[0].Id}"))
            Assert.Single(JsonSerializer.Deserialize<List<PhotoDto>>(await res.Content.ReadAsStringAsync(), Json.Options)!);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/photos/{list[0].Id}")).StatusCode);

        // Un mecánico (sin permiso de crear piezas) no sube fotos
        var seller = await api.ClientAsAsync(Role.Mecanico, "Mecánico Fotos");
        (status, _) = await Upload(seller, p.Id, Jpeg());
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }
}
