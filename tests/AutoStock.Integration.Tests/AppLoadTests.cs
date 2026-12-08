using AutoStock.Domain.Identity;

namespace AutoStock.Integration.Tests;

/// <summary>Lo que la app carga al abrir: todas las rutas de lectura responden para Administración.</summary>
[Collection("api")]
public sealed class AppLoadTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task La_app_carga_todo_al_abrir()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var http = await api.ClientAsAsync(Role.Admin, "Admin Carga");
        string[] routes =
        [
            "/api/dashboard", "/api/settings", "/api/catalog/categories", "/api/catalog/sale-units", "/api/catalog/vehicles",
            "/api/catalog/products/full", "/api/inventory/stock", "/api/sales/full", "/api/special-orders", "/api/purchasing/suppliers",
            "/api/purchasing/orders", "/api/cash/sessions", "/api/cash/expenses", "/api/workshop/requests", "/api/inventory/movements?take=200",
            "/api/inventory/adjustments", "/api/counts", "/api/returns", "/api/returns/claims", "/api/catalog/lost-demand", "/api/approvals",
            "/api/users", "/api/users/access-log", "/api/clients?take=100",
        ];
        foreach (var r in routes)
        {
            using var res = await http.GetAsync(r, Ct);
            Assert.True(res.IsSuccessStatusCode, $"{r} respondió {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(Ct)}");
        }
    }
}
