using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AutoStock.Api.Endpoints;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Approvals;
using AutoStock.Application.Cash;
using AutoStock.Application.Catalog;
using AutoStock.Application.Identity;
using AutoStock.Application.Inventory;
using AutoStock.Application.Returns;
using AutoStock.Application.Sales;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Cash;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Sales;
using AutoStock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AutoStock.Integration.Tests;

/// <summary>Sesión completa, PDF, pedidos especiales, caja, gastos, reclamos y vencimiento de cotizaciones.</summary>
[Collection("api")]
public sealed class MoreFlowsTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ProductInput Product(string name, decimal price, decimal cost) => new(
        name, "Marca Z", false, "motor", null, "Unidad", null, null, cost, price, 0, false, false, null, "A-01-1",
        JsonDocument.Parse("{}").RootElement, null, null, null);

    private static async Task<ApprovalDto> PendingFor(HttpClient admin, Guid subjectId, ApprovalKind kind) =>
        Assert.Single(await admin.GetOk<List<ApprovalDto>>("/api/approvals"), a => a.SubjectId == subjectId && a.Kind == kind);

    private static Task<ApprovalDto> Approve(HttpClient admin, Guid approvalId) =>
        admin.PostOk<ApprovalDto>($"/api/approvals/{approvalId}/decide", new DecideInput(true, null));

    private static async Task EnsureCashOpen(HttpClient admin)
    {
        var res = await admin.GetAsync("/api/cash/current", Ct);
        if (res.StatusCode == HttpStatusCode.NoContent)
            await admin.PostOk<CashSessionDto>("/api/cash/open", new OpenCashInput(new() { ["b100"] = 1, ["b50"] = 1 }, null));
    }

    private async Task<User> UserWithPasswordAsync(Role role, string password)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var u = new User($"Persona {role}", $"{Guid.NewGuid():N}@prueba.test", role, null, null, DateTimeOffset.UtcNow);
        u.SetPassword(hasher.Hash(password));
        db.Users.Add(u);
        await db.SaveChangesAsync(Ct);
        return u;
    }

    private static string RefreshCookie(HttpResponseMessage res) =>
        Regex.Match(string.Join(";", res.Headers.GetValues("Set-Cookie")), "as_refresh=([^;]+)").Groups[1].Value;

    [Fact]
    public async Task Administrador_entra_con_codigo_por_correo_y_renueva_la_sesion()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var u = await UserWithPasswordAsync(Role.Admin, "Clave-segura-123");
        var http = api.Factory.CreateClient();

        var bad = await http.PostAsJsonAsync("/api/auth/login", new LoginInput(u.Email, "otra-clave-xx", null), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);

        var step1 = await http.PostOk<AuthResult>("/api/auth/login", new LoginInput(u.Email, "Clave-segura-123", null), idempotent: false);
        Assert.True(step1.MfaRequired);
        Assert.Null(step1.AccessToken);
        var code = Regex.Match(api.Mail.LastTo(u.Email).Subject, @"\d{6}").Value;

        using var otpRes = await http.PostAsJsonAsync("/api/auth/otp", new OtpInput(step1.ChallengeId!.Value, code, TrustDevice: true), Ct);
        Assert.Equal(HttpStatusCode.OK, otpRes.StatusCode);
        var step2 = JsonSerializer.Deserialize<AuthResult>(await otpRes.Content.ReadAsStringAsync(Ct), Application.Common.Json.Options)!;
        Assert.NotNull(step2.AccessToken);
        Assert.NotNull(step2.DeviceToken);
        Assert.Null(step2.RefreshToken); // el refresh va solo en la cookie HttpOnly
        var refresh = RefreshCookie(otpRes);

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", step2.AccessToken);
        var me = await http.GetOk<MeDto>("/api/auth/me");
        Assert.Equal(Role.Admin, me.Role);

        // Con el equipo de confianza ya no pide código
        var trusted = await http.PostOk<AuthResult>("/api/auth/login", new LoginInput(u.Email, "Clave-segura-123", step2.DeviceToken), idempotent: false);
        Assert.False(trusted.MfaRequired);

        // Refresh rotativo. Dos pestañas que renuevan a la vez con el mismo refresh: ambas siguen
        var renewed = await http.PostOk<AuthResult>("/api/auth/refresh", new RefreshBody(refresh), idempotent: false);
        Assert.NotNull(renewed.AccessToken);
        var sameMoment = await http.PostOk<AuthResult>("/api/auth/refresh", new RefreshBody(refresh), idempotent: false);
        Assert.NotNull(sameMoment.AccessToken);

        // Fuera del margen, el refresh viejo es un posible robo: se rechaza y se cierran todas las sesiones
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
            await db.Database.ExecuteSqlAsync($"UPDATE identity.sessions SET rotated_at = rotated_at - interval '5 minutes' WHERE principal_id = {u.Id} AND rotated_at IS NOT NULL", Ct);
        }
        var stolen = await http.PostAsJsonAsync("/api/auth/refresh", new RefreshBody(refresh), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, stolen.StatusCode);
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
            Assert.False(await db.Sessions.AnyAsync(s => s.PrincipalId == u.Id && s.RevokedAt == null, Ct));
        }
    }

    [Fact]
    public async Task Cuenta_nueva_crea_su_clave_con_el_enlace_y_un_cambio_de_rol_corta_la_sesion()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Usuarios");
        var email = $"{Guid.NewGuid():N}@prueba.test";
        var created = await admin.PostOk<UserDto>("/api/users", new UserInput("Secretaria Nueva", email, Role.Secretaria, null, null));
        Assert.False(created.HasPassword);

        var token = Uri.UnescapeDataString(Regex.Match(api.Mail.LastTo(email).Html, @"token=([^""&<]+)").Groups[1].Value);
        var http = api.Factory.CreateClient();
        var weak = await http.PostAsJsonAsync("/api/auth/password/set", new SetPasswordInput(token, "corta"), Ct);
        Assert.Equal(HttpStatusCode.Conflict, weak.StatusCode);
        var set = await http.PostAsJsonAsync("/api/auth/password/set", new SetPasswordInput(token, "Mi-clave-larga-1"), Ct);
        Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);

        var login = await http.PostOk<AuthResult>("/api/auth/login", new LoginInput(email, "Mi-clave-larga-1", null), idempotent: false);
        Assert.False(login.MfaRequired); // la Secretaria no necesita código
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/auth/me", Ct)).StatusCode);

        using var patch = new HttpRequestMessage(HttpMethod.Patch, $"/api/users/{created.Id}")
        { Content = JsonContent.Create(new UserPatch(null, null, Role.Mecanico, null, null, null, null), options: Application.Common.Json.Options) };
        Assert.True((await admin.SendAsync(patch, Ct)).IsSuccessStatusCode);
        api.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>().Remove($"stamp:{created.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/auth/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task Cotizacion_y_factura_se_ven_y_descargan_en_PDF_por_su_enlace()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin PDF");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Amortiguador delantero", 65, 40));
        await admin.PostOk<StockDto>("/api/inventory/initial-stock", new InitialStockInput(p.Id, 3, "A-01-1", 40, null));
        var quote = await admin.PostOk<SaleDto>("/api/sales", new SaveQuoteInput(null, "Tucson 2020", "mostrador", [new LineInput(p.Id, 2, null, null, null, null, null)], null));
        var sent = await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/send", new SendInput(SendChannel.Whatsapp, "+50760000000"), idempotent: false);
        var token = sent.ShareUrl!.Split('/').Last();

        var anon = api.Factory.CreateClient();
        var sheet = await anon.GetOk<ClientSheet>($"/api/public/quotes/{token}");
        Assert.Equal(quote.QuoteNumber, sheet.Number);
        Assert.All(sheet.Lines, l => Assert.Equal(p.Key, l.Code)); // solo la llave, nunca OEM ni proveedor
        await AssertPdf(anon, $"/api/public/quotes/{token}/pdf");

        await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/approve", new { });
        await EnsureCashOpen(admin);
        await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/charge", new ChargeInput([new PaymentInput(PaymentMethod.Tarjeta, quote.Total, "1234")]));
        var sold = await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/deliver", new DeliverInput(null));
        Assert.NotNull(sold.Invoice);
        Assert.Equal(FiscalStatus.SinPac, sold.Invoice!.FiscalStatus);
        await AssertPdf(anon, $"/api/public/invoices/{sold.Invoice.Token}/pdf");

        var missing = await anon.GetAsync("/api/public/quotes/no-existe", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static async Task AssertPdf(HttpClient http, string url)
    {
        var res = await http.GetAsync(url, Ct);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync(Ct));
        Assert.Equal("application/pdf", res.Content.Headers.ContentType?.MediaType);
        var bytes = await res.Content.ReadAsByteArrayAsync(Ct);
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        // Para revisar el diseño a ojo: AUTOSTOCK_PDF_OUT=carpeta
        if (Environment.GetEnvironmentVariable("AUTOSTOCK_PDF_OUT") is { Length: > 0 } dir)
            await File.WriteAllBytesAsync(Path.Combine(dir, url.Contains("invoices") ? "factura.pdf" : "cotizacion.pdf"), bytes, Ct);
    }

    [Fact]
    public async Task Pedido_especial_con_abono_autorizado_y_saldo_pagado()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Pedidos");
        await EnsureCashOpen(admin);
        // Con el 50 % de abono se abre directo
        var full = await admin.PostOk<SpecialOrderDto>("/api/special-orders",
            new SpecialOrderInput(null, "Espejo retrovisor", null, 80, null, null, new PaymentInput(PaymentMethod.Efectivo, 40, null)));
        Assert.Equal(SpecialOrderStatus.Abonado, full.Status);

        // Con menos, Administración lo autoriza
        var order = await admin.PostOk<SpecialOrderDto>("/api/special-orders",
            new SpecialOrderInput(null, "Faro LED Hilux 2022", null, 200, null, null, new PaymentInput(PaymentMethod.Efectivo, 50, null)));
        Assert.Equal(SpecialOrderStatus.PorAutorizar, order.Status);
        Assert.Equal(150, order.Balance);
        await Approve(admin, (await PendingFor(admin, order.Id, ApprovalKind.Pedido)).Id);

        await admin.PostOk<SpecialOrderDto>($"/api/special-orders/{order.Id}/advance", new { }, idempotent: false);
        var paid = await admin.PostOk<SpecialOrderDto>($"/api/special-orders/{order.Id}/payments", new PaymentInput(PaymentMethod.Efectivo, 150, null));
        Assert.Equal(0, paid.Balance);
    }

    [Fact]
    public async Task Retiro_para_deposito_y_gasto_pasan_por_aprobacion()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Movimientos");
        await EnsureCashOpen(admin);

        var retiro = await admin.PostOk<CashMoveDto>("/api/cash/moves", new CashMoveInput(CashMoveType.Retiro, PaymentMethod.Efectivo, 50, "Banco General", null, null));
        Assert.Equal(CashMoveStatus.PorConfirmar, retiro.Status);
        await Approve(admin, (await PendingFor(admin, retiro.Id, ApprovalKind.Deposito)).Id);

        var gasto = await admin.PostOk<ExpenseDto>("/api/cash/expenses", new ExpenseInput("Limpieza", "Mantenimiento", ExpenseArea.Repuestos, 100, 12.5m));
        Assert.Equal(ExpenseStatus.Solicitado, gasto.Status);
        await Approve(admin, (await PendingFor(admin, gasto.Id, ApprovalKind.Gasto)).Id);
        var pagado = await admin.PostOk<ExpenseDto>($"/api/cash/expenses/{gasto.Id}/pay", new { });
        Assert.Equal(ExpenseStatus.Pagado, pagado.Status);

        var current = await admin.GetOk<CashSessionDto>("/api/cash/current");
        Assert.Contains(current.Ledger, l => l.Amount == 12.5m);
    }

    [Fact]
    public async Task Reclamo_a_proveedor_enviado_y_respondido()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Reclamos");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Alternador", 150, 95));
        await admin.PostOk<StockDto>("/api/inventory/initial-stock", new InitialStockInput(p.Id, 1, "C-01-1", 95, null));

        var claim = await admin.PostOk<ClaimDto>("/api/returns/claims", new ClaimInput(p.Id, 1, null, null, "No carga"));
        Assert.Equal(ClaimStatus.PorEnviar, claim.Status);
        await admin.PostOk<ClaimDto>($"/api/returns/claims/{claim.Id}/send", new { }, idempotent: false);
        var answered = await admin.PostOk<ClaimDto>($"/api/returns/claims/{claim.Id}/answer", new ClaimAnswerInput(ClaimAnswer.Credito, "Nota del proveedor", null), idempotent: false);
        Assert.Equal(ClaimStatus.Credito, answered.Status);
    }

    [Fact]
    public async Task Cotizacion_enviada_vence_y_libera()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Vencimiento");
        var p = await admin.PostOk<ProductDto>("/api/catalog/products", Product("Termostato", 18, 9));
        var quote = await admin.PostOk<SaleDto>("/api/sales", new SaveQuoteInput(null, null, "mostrador", [new LineInput(p.Id, 1, null, null, null, null, null)], null));
        await admin.PostOk<SaleDto>($"/api/sales/{quote.Id}/send", new SendInput(SendChannel.Correo, "cliente@prueba.test"), idempotent: false);

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AutoStockDbContext>();
            await db.Database.ExecuteSqlAsync($"UPDATE sales.documents SET valid_until = now() - interval '1 day' WHERE id = {quote.Id}", Ct);
            var n = await scope.ServiceProvider.GetRequiredService<SalesService>().ExpireAsync(Ct);
            Assert.True(n >= 1);
        }
        var after = await admin.GetOk<SaleDto>($"/api/sales/{quote.Id}");
        Assert.Equal(SaleStatus.Vencida, after.Status);
    }
}
