using System.Net.Http.Json;
using System.Text.Json;
using AutoStock.Application.Approvals;
using AutoStock.Application.Cash;
using AutoStock.Application.Catalog;
using AutoStock.Application.Inventory;
using AutoStock.Application.Purchasing;
using AutoStock.Application.Returns;
using AutoStock.Application.Sales;
using AutoStock.Application.Workshop;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Cash;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Purchasing;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Workshop;
using AutoStock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AutoStock.Integration.Tests;

/// <summary>Compras, Taller, conteos, precios, devoluciones y caja: cada flujo de punta a punta con su aprobación.</summary>
[Collection("api")]
public sealed class OperationsFlowTests(ApiFixture api)
{
    private static ProductInput Product(string name, decimal price, decimal cost, string location = "A-01-1") => new(
        name, "Marca Y", false, "motor", null, "Unidad", null, null, cost, price, 0, false, false, null, location,
        JsonDocument.Parse("{}").RootElement, null, null, null);

    private static async Task<ApprovalDto> PendingFor(HttpClient admin, Guid subjectId, ApprovalKind kind)
    {
        var list = await admin.GetOk<List<ApprovalDto>>("/api/approvals");
        return Assert.Single(list, a => a.SubjectId == subjectId && a.Kind == kind);
    }

    private static Task<ApprovalDto> Decide(HttpClient admin, Guid approvalId, bool ok = true, string? note = null) =>
        admin.PostOk<ApprovalDto>($"/api/approvals/{approvalId}/decide", new DecideInput(ok, note ?? (ok ? null : "No corresponde")));

    private static async Task EnsureCashOpen(HttpClient admin)
    {
        var res = await admin.GetAsync("/api/cash/current");
        if (res.StatusCode == System.Net.HttpStatusCode.NoContent)
            await admin.PostOk<CashSessionDto>("/api/cash/open", new OpenCashInput(new() { ["b100"] = 1, ["b50"] = 1 }, null));
    }

    private static async Task<SaleDto> SellAsync(HttpClient admin, Guid productId, decimal qty)
    {
        var quote = await admin.PostOk<SaleDto>("/api/sales", new SaveQuoteInput(null, null, "mostrador", [new LineInput(productId, qty, null, null, null, null, null)], null));
        await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/approve", new { });
        await EnsureCashOpen(admin);
        await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/charge", new ChargeInput([new PaymentInput(PaymentMethod.Efectivo, quote.Total, null)]));
        return await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/deliver", new DeliverInput(null));
    }

    [Fact]
    public async Task Compra_aprobada_y_recibida_con_una_danada_a_cuarentena()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Compras");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Bomba de agua", 45, 28));
        var sup = await admin.PostOk<SupplierDto>("/api/purchasing/suppliers", new SupplierInput("Repuestos del Istmo", null, null, null, "Panamá", 3, "Contado", 4, true, null));

        var po = await admin.PostOk<PurchaseDto>("/api/purchasing/orders", new PurchaseInput(sup.Id, "Reponer", [new PurchaseLineInput(p.Id, 6, 28, null)]));
        Assert.Equal(PurchaseStatus.Pendiente, po.Status);
        await Decide(admin, (await PendingFor(admin, po.Id, ApprovalKind.Compra)).Id);
        await admin.PostOk<PurchaseDto>($"/api/purchasing/orders/{po.Id}/send", new { }, idempotent: false);

        var received = await admin.PostOk<PurchaseDto>($"/api/purchasing/orders/{po.Id}/receive",
            new ReceiveInput([new ReceiveLineInput(p.Id, 5, 1, "A-02-1")], "Chofer", "FAC-991"));
        Assert.Equal(PurchaseStatus.Recibida, received.Status);

        var stock = await admin.GetOk<StockDto>($"/api/inventory/stock/{p.Id}");
        Assert.Equal(5, stock.A);
        Assert.Equal(1, stock.C);
        Assert.Equal(5, stock.AvailableCounter);
    }

    [Fact]
    public async Task Taller_pide_se_aprueba_por_monto_y_se_entrega_con_evento_para_AutoClient()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Taller");
        var mech = await api.ClientAsAsync(Role.Mecanico, "Mecánico Pruebas");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Kit de clutch", 180, 120));
        await admin.PostOk<StockDto>("/api/inventory/initial-stock", new InitialStockInput(p.Id, 2, "A-01-2", 120, null));

        var req = await mech.PostOk<PartRequestDto>("/api/workshop/requests", new PartRequestInput("OT-9001", "Hilux", p.Id, 1, null, null));
        Assert.Equal(PartRequestStatus.PendienteAprobacion, req.Status); // B/.120 supera el umbral de B/.100
        Assert.Null(req.UnitCost); // el mecánico no ve costos

        await Decide(admin, (await PendingFor(admin, req.Id, ApprovalKind.Taller)).Id);
        await admin.PostOk<PartRequestDto>($"/api/workshop/requests/{req.Id}/reserve", new { });
        var delivered = await admin.PostOk<PartRequestDto>($"/api/workshop/requests/{req.Id}/deliver", new WorkshopDeliverInput(null));
        Assert.Equal(PartRequestStatus.Entregada, delivered.Status);

        var stock = await admin.GetOk<StockDto>($"/api/inventory/stock/{p.Id}");
        Assert.Equal(1, stock.A);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
        var events = await db.Outbox.Where(m => m.Type == "taller.pieza_entregada").ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains(events, m => m.Payload.Contains("OT-9001"));
    }

    [Fact]
    public async Task Precio_fuera_del_limite_espera_aprobacion()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Precios");
        var sec = await api.ClientAsAsync(Role.Secretaria, "Secretaria Precios");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Radiador", 100, 60));

        var quote = await sec.PostOk<SaleDto>("/api/sales", new SaveQuoteInput(null, null, "mostrador", [new LineInput(p.Id, 1, 80, null, null, null, null)], null));
        Assert.Equal(SaleStatus.PrecioPorAutorizar, quote.Status);

        await Decide(admin, (await PendingFor(admin, quote.Id, ApprovalKind.Precio)).Id);
        var after = await sec.GetOk<SaleDto>($"/api/sales/{quote.Id}");
        Assert.NotEqual(SaleStatus.PrecioPorAutorizar, after.Status);
        Assert.Equal(85.60m, after.Total); // 80 + 7 %
    }

    [Fact]
    public async Task Conteo_con_diferencia_ajusta_al_aprobar()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Conteo");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Sensor de oxígeno", 55, 30, "A-07-1"));
        await admin.PostOk<StockDto>("/api/inventory/initial-stock", new InitialStockInput(p.Id, 5, "A-07-1", 30, null));

        var count = await admin.PostOk<CountDto>("/api/counts", new StartCountInput("A-07", false));
        var line = Assert.Single(count.Lines, l => l.ProductId == p.Id);
        using (var put = await admin.PutAsJsonAsync($"/api/counts/{count.Id}/lines/{line.Index}", new CountLineInput(4, null), Application.Common.Json.Options, TestContext.Current.CancellationToken))
            Assert.True(put.IsSuccessStatusCode, await put.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await admin.PostOk<CountDto>($"/api/counts/{count.Id}/close", new CloseCountInput([new CountResolution(line.Index, CountCause.ErrorRegistro, "Se contó mal al recibir", null)]));

        await Decide(admin, (await PendingFor(admin, count.Id, ApprovalKind.Conteo)).Id);
        var stock = await admin.GetOk<StockDto>($"/api/inventory/stock/{p.Id}");
        Assert.Equal(4, stock.A);
    }

    [Fact]
    public async Task Devolucion_con_nota_de_credito_y_reintegro_a_venta()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Devoluciones");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Bujía iridium", 12, 6));
        await admin.PostOk<StockDto>("/api/inventory/initial-stock", new InitialStockInput(p.Id, 4, "A-01-3", 6, null));
        var sale = await SellAsync(admin, p.Id, 2);

        var ret = await admin.PostOk<ReturnDto>("/api/returns", new AddReturnInput(sale.Id, p.Id, 1, ReturnKind.Error, "Se llevó una de más", null));
        Assert.Equal(1, (await admin.GetOk<StockDto>($"/api/inventory/stock/{p.Id}")).C); // entra a Cuarentena

        await admin.PostOk<ReturnDto>($"/api/returns/{ret.Id}/resolve", new ResolveClientInput(ClientResolution.Nota, "Nota de crédito"));
        var credit = await admin.GetOk<ReturnDto>($"/api/returns/{ret.Id}");
        Assert.NotNull(credit.Credit);

        await admin.PostOk<ReturnDto>($"/api/returns/{ret.Id}/verify", new VerifyReturnInput(FaultCause.Cliente, true, ReturnOutcome.Reintegrar, "Sellada", "A-01-3", null, null));
        var stock = await admin.GetOk<StockDto>($"/api/inventory/stock/{p.Id}");
        Assert.Equal(3, stock.A);
        Assert.Equal(0, stock.C);
    }

    [Fact]
    public async Task Cierre_de_caja_cuadrado()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Caja");
        await EnsureCashOpen(admin);
        var current = await admin.GetOk<CashSessionDto>("/api/cash/current");
        var cash = current.Expected.GetValueOrDefault(PaymentMethod.Efectivo);
        var cents = (int)Math.Round(cash * 100);
        var count = new Dictionary<string, int> { ["b100"] = cents / 10000, ["m001"] = cents % 10000 };
        var closed = await admin.PostOk<CashSessionDto>("/api/cash/close", new CloseCashInput(count, current.Expected, 150 <= cash ? 150 : cash, null));
        Assert.Equal(CashSessionStatus.Cerrada, closed.Status);
        Assert.Equal(0, closed.Difference);
    }
}
