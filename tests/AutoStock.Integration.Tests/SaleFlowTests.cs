using System.Text.Json;
using AutoStock.Application.Cash;
using AutoStock.Application.Catalog;
using AutoStock.Application.Inventory;
using AutoStock.Application.Sales;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Sales;

namespace AutoStock.Integration.Tests;

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;

[Collection("api")]
public sealed class SaleFlowTests(ApiFixture api)
{
    private static ProductInput Product(string name, decimal price, decimal cost, string unit = "Unidad") => new(
        name, "Marca X", false, "motor", null, unit, null, null, cost, price, 1, false, false, null, "A-01-1",
        JsonDocument.Parse("{}").RootElement, null, null, null);

    [Fact]
    public async Task Cotizar_cobrar_y_entregar_descuenta_existencias_y_numera()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Prueba");

        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Filtro de aceite", 8.50m, 4m));
        Assert.Equal("activo", ProductStatus(p));
        await admin.PostOk<StockDto>("/api/inventory/initial-stock", new InitialStockInput(p.Id, 10, "A-01-1", 4m, "Inventario inicial"));

        var quote = await admin.PostOk<SaleDto>("/api/sales", new SaveQuoteInput(null, "Hilux 2018", "mostrador",
            [new LineInput(p.Id, 3, null, null, null, null, null)], null));
        Assert.StartsWith("C-", quote.QuoteNumber);
        Assert.Equal(27.29m, quote.Total); // 25.50 + 7 %

        var approved = await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/approve", new { });
        Assert.Equal(SaleStatus.Aprobada, approved.Status);
        var reserved = await admin.GetOk<StockDto>($"/api/inventory/stock/{p.Id}");
        Assert.Equal(7, reserved.AvailableCounter);

        await admin.PostOk<CashSessionDto>("/api/cash/open", new OpenCashInput(new() { ["b100"] = 1, ["b50"] = 1 }, null));
        await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/charge", new ChargeInput([new PaymentInput(PaymentMethod.Efectivo, 27.29m, null)]));
        var sold = await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/deliver", new DeliverInput(null));

        Assert.Equal(SaleStatus.Facturada, sold.Status);
        Assert.StartsWith("V-", sold.SaleNumber);
        var after = await admin.GetOk<StockDto>($"/api/inventory/stock/{p.Id}");
        Assert.Equal(7, after.A);
        Assert.Equal(7, after.AvailableCounter);
    }

    [Fact]
    public async Task Venta_por_litro_acepta_decimales()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Litros");
        var oil = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Aceite 15W-40 a granel", 6m, 3.2m, "Litro"));
        Assert.False(oil.TrackUnits);
        var stock = await admin.PostOk<StockDto>("/api/inventory/initial-stock", new InitialStockInput(oil.Id, 20.5m, "A-01-1", 3.2m, null));
        Assert.Equal(20.5m, stock.A);

        var quote = await admin.PostOk<SaleDto>("/api/sales", new SaveQuoteInput(null, null, "mostrador",
            [new LineInput(oil.Id, 4.25m, null, null, null, null, null)], null));
        Assert.Equal(25.50m, quote.Gross);
    }

    [Fact]
    public async Task La_secretaria_no_ve_costos_ni_aprueba()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Costos");
        var sec = await api.ClientAsAsync(Role.Secretaria, "Secretaria Prueba");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Pastillas de freno", 30m, 18m));

        var seen = await sec.GetOk<ProductDto>($"/api/catalog/products/{p.Id}");
        Assert.Null(seen.Cost);

        var (status, code) = await sec.PostError("/api/inventory/initial-stock", new InitialStockInput(p.Id, 5, "A-01-1", 18m, null));
        Assert.Equal(403, status);
        Assert.Equal("permiso.denegado", code);
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var client = await api.ClientAsAsync(Role.Mecanico, "Mecánico");
        client.DefaultRequestHeaders.Authorization = null;
        var res = await client.GetAsync("/api/sales", TestContext.Current.CancellationToken);
        Assert.Equal(401, (int)res.StatusCode);
    }

    private static string ProductStatus(ProductDto p) => JsonSerializer.Serialize(p.Status, Application.Common.Json.Options).Trim('"');
}
