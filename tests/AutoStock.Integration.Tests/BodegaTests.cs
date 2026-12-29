using System.Net.Http.Json;
using System.Text.Json;
using AutoStock.Application.Catalog;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Application.Settings;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Settings;

namespace AutoStock.Integration.Tests;

/// <summary>Bodegas, estanterías y subdivisiones configurables.</summary>
[Collection("api")]
public sealed class BodegaTests(ApiFixture api)
{
    private static string Tag() => Guid.NewGuid().ToString("N")[..6];

    private static async Task<(int Status, string Code, SettingsDto? Body)> Send(HttpClient http, HttpMethod method, string url, object? body = null)
    {
        using var req = new HttpRequestMessage(method, url);
        if (body is not null) req.Content = JsonContent.Create(body, options: Json.Options);
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var res = await http.SendAsync(req);
        var text = await res.Content.ReadAsStringAsync();
        if (res.IsSuccessStatusCode) return ((int)res.StatusCode, "", JsonSerializer.Deserialize<SettingsDto>(text, Json.Options));
        var code = text.Length > 0 && JsonDocument.Parse(text).RootElement.TryGetProperty("code", out var c) ? c.GetString() ?? "" : "";
        return ((int)res.StatusCode, code, null);
    }

    [Fact]
    public async Task Bodega_nueva_con_estanterias_y_subdivisiones_vende_como_su_tipo()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Bodegas");
        var t = Tag();

        // Nace con estantería 01 y subdivisión 1
        var s = await admin.PostOk<SettingsDto>("/api/settings/zones", new ZoneInput(ZoneCode.A, $"Inventario {t}", null));
        var bodega = Assert.Single(s.Zones, z => z.Name == $"Inventario {t}");
        Assert.Equal(ZoneCode.A, bodega.Kind);
        Assert.Matches("^A[0-9]{1,2}$", bodega.Code);
        var first = Assert.Single(s.Shelves, x => x.Code.StartsWith(bodega.Code + "-"));
        Assert.Equal($"{bodega.Code}-01", first.Code);
        Assert.Equal(1, first.Levels);

        // Mismo nombre: no
        Assert.Equal("bodega.repetida", (await admin.PostError("/api/settings/zones", new ZoneInput(ZoneCode.B, $"inventario {t}", null))).Code);

        // Renombrar
        var (status, _, body) = await Send(admin, HttpMethod.Put, $"/api/settings/zones/{bodega.Code.ToLowerInvariant()}", new ZoneDto(bodega.Code, $"Depósito {t}", "Atrás"));
        Assert.Equal(200, status);
        Assert.Contains(body!.Zones, z => z.Code == bodega.Code && z.Name == $"Depósito {t}" && z.Hint == "Atrás");

        // Otra estantería: toma el número siguiente; subdivisiones 1 → 3
        s = await admin.PostOk<SettingsDto>("/api/settings/shelves", new ShelfInput(bodega.Code, "Vitrina", null));
        Assert.Contains(s.Shelves, x => x.Code == $"{bodega.Code}-02" && x.Name == "Vitrina" && x.Levels == 1);
        (status, _, body) = await Send(admin, HttpMethod.Put, $"/api/settings/shelves/{bodega.Code}-02", new ShelfPatch(null, 3));
        Assert.Equal(200, status);
        Assert.Contains(body!.Shelves, x => x.Code == $"{bodega.Code}-02" && x.Name == "Vitrina" && x.Levels == 3);

        // Mercancía en la subdivisión 3: cuenta como zona de venta (A)
        var plan = new LoadPlan($"bodega-{t}.xlsx", null, null, null, null, null, null,
            [new([2], LoadMode.Crear, null, $"Filtro {t}", "Marca", "filtros", null, "Unidad", 3, 6, 1, null, null, [], [], null, [new LoadPlace($"{bodega.Code}-02-3", 5)])]);
        var load = await admin.PostOk<LoadBatchDto>("/api/catalog/loads", plan);
        var item = Assert.Single((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q=Filtro%20{t}&all=true")).Items);
        var st = await admin.GetOk<StockDto>($"/api/inventory/stock/{item.Id}");
        Assert.Equal(5m, st.A);
        Assert.Equal(5m, st.AvailableCounter);

        // Con mercancía no se quita la subdivisión, la estantería ni la bodega
        Assert.Equal("estante.ocupado", (await Send(admin, HttpMethod.Put, $"/api/settings/shelves/{bodega.Code}-02", new ShelfPatch(null, 2))).Code);
        Assert.Equal("bodega.ocupada", (await Send(admin, HttpMethod.Delete, $"/api/settings/shelves/{bodega.Code}-02")).Code);
        Assert.Equal("bodega.ocupada", (await Send(admin, HttpMethod.Delete, $"/api/settings/zones/{bodega.Code}")).Code);

        // Una bodega que no existe no recibe carga
        var bad = plan with { FileName = $"mala-{t}.xlsx", Products = [plan.Products[0] with { Name = $"Otro {t}", Places = [new LoadPlace("A99-01-1", 1)] }] };
        Assert.Equal(422, (await admin.PostError("/api/catalog/loads", bad)).Status);

        // Las de siempre no se quitan
        Assert.Equal("bodega.base", (await Send(admin, HttpMethod.Delete, "/api/settings/zones/A")).Code);
        Assert.Equal("estante.base", (await Send(admin, HttpMethod.Delete, "/api/settings/shelves/A-01")).Code);

        // Vacía, se quita con sus estanterías
        await admin.PostOk<LoadBatchDto>($"/api/catalog/loads/{load.Id}/undo", new { }, idempotent: false);
        (status, _, body) = await Send(admin, HttpMethod.Put, $"/api/settings/shelves/{bodega.Code}-02", new ShelfPatch("", 2));
        Assert.Equal(200, status);
        Assert.Contains(body!.Shelves, x => x.Code == $"{bodega.Code}-02" && x.Name == null && x.Levels == 2);
        (status, _, body) = await Send(admin, HttpMethod.Delete, $"/api/settings/zones/{bodega.Code}");
        Assert.Equal(200, status);
        Assert.DoesNotContain(body!.Zones, z => z.Code == bodega.Code);
        Assert.DoesNotContain(body.Shelves, x => x.Code.StartsWith(bodega.Code + "-"));
    }

    [Fact]
    public void Codigos_de_ubicacion_con_bodega()
    {
        Assert.True(Locations.IsValid("A-01-2"));
        Assert.True(Locations.IsValid("A2-01-2"));
        Assert.True(Locations.IsValid("B12-03"));
        Assert.False(Locations.IsValid("A1-01"));
        Assert.False(Locations.IsValid("A0-01"));
        Assert.False(Locations.IsValid("D-01"));
        Assert.Equal(ZoneCode.B, Locations.ZoneOf("B3-02-1"));
        Assert.Equal("B3", Locations.BodegaOf("b3-02-1"));
        Assert.Equal("B3-02", Locations.ShelfOf("B3-02-1"));
    }
}
