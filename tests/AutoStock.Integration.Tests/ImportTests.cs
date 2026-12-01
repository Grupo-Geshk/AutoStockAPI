using System.Net.Http.Headers;
using System.Text;
using AutoStock.Application.Catalog;
using AutoStock.Application.Inventory;
using AutoStock.Domain.Identity;

namespace AutoStock.Integration.Tests;

[Collection("api")]
public sealed class ImportTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<ImportResult> Upload(HttpClient http, string csv, bool apply, Encoding? enc = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent((enc ?? Encoding.UTF8).GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "inventario.csv");
        using var res = await http.PostAsync($"/api/catalog/import?apply={apply.ToString().ToLowerInvariant()}", form, Ct);
        var body = await res.Content.ReadAsStringAsync(Ct);
        Assert.True(res.IsSuccessStatusCode, body);
        return System.Text.Json.JsonSerializer.Deserialize<ImportResult>(body, Application.Common.Json.Options)!;
    }

    [Fact]
    public async Task La_plantilla_se_valida_y_se_carga_con_existencias_decimales()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Importa");
        var template = Encoding.UTF8.GetString((await admin.GetByteArrayAsync("/api/catalog/import/template", Ct)).Skip(3).ToArray());

        var check = await Upload(admin, template, apply: false);
        Assert.False(check.Applied);
        Assert.Equal(2, check.Valid);
        Assert.Equal(67.5m, check.Units);

        var done = await Upload(admin, template, apply: true);
        Assert.True(done.Applied);
        Assert.Equal(2, done.Created);
        var page = await admin.GetOk<Application.Common.Page<ProductListItem>>("/api/catalog/products?q=granel%20shell");
        var oil = Assert.Single(page.Items);
        Assert.Equal(55.5m, (await admin.GetOk<StockDto>($"/api/inventory/stock/{oil.Id}")).A);
        var byOem = await admin.GetOk<Application.Common.Page<ProductListItem>>("/api/catalog/products?q=90915-YZZE1");
        Assert.NotEmpty(byOem.Items);
    }

    [Fact]
    public async Task Con_errores_no_carga_nada_y_dice_que_fila_falla()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Errores");
        var csv = "categoria,nombre,unidad,precio,cantidad,ubicacion\r\n" +
                  "Frenos,Pastilla trasera,Unidad,25.00,4,A-03-1\r\n" +
                  "Inventada,Cosa rara,Unidad,10,1,A-03-1\r\n" +
                  "Frenos,Disco,Unidad,abc,1.5,Z-9\r\n";
        var r = await Upload(admin, csv, apply: true, Encoding.Latin1);
        Assert.False(r.Applied);
        Assert.Equal(1, r.Valid);
        Assert.Contains(r.Results.Single(x => x.Row == 3).Errors, e => e.Contains("Inventada"));
        var row4 = r.Results.Single(x => x.Row == 4).Errors;
        Assert.Contains(row4, e => e.Contains("abc"));
        Assert.Contains(row4, e => e.Contains("decimales"));
        Assert.Contains(row4, e => e.Contains("Z-9"));
        Assert.Empty((await admin.GetOk<Application.Common.Page<ProductListItem>>("/api/catalog/products?q=Pastilla%20trasera")).Items);
    }

    [Fact]
    public async Task La_secretaria_no_puede_importar()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var sec = await api.ClientAsAsync(Role.Secretaria, "Secretaria Importa");
        using var form = new MultipartFormDataContent { { new StringContent("categoria;nombre\r\nFrenos;X\r\n"), "file", "a.csv" } };
        var res = await sec.PostAsync("/api/catalog/import", form, Ct);
        Assert.Equal(403, (int)res.StatusCode);
    }
}
