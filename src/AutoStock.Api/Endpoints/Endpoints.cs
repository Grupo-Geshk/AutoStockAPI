using AutoStock.Api.Http;
using AutoStock.Api.Security;
using AutoStock.Application.Approvals;
using AutoStock.Application.Cash;
using AutoStock.Application.Catalog;
using AutoStock.Application.Clients;
using AutoStock.Application.History;
using AutoStock.Application.Identity;
using AutoStock.Application.Platform;
using AutoStock.Application.Inventory;
using AutoStock.Application.Purchasing;
using AutoStock.Application.Returns;
using AutoStock.Application.Sales;
using AutoStock.Application.Settings;
using AutoStock.Application.Workshop;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Common;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Purchasing;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Settings;
using Microsoft.AspNetCore.Mvc;

namespace AutoStock.Api.Endpoints;

public sealed record RefreshBody(string RefreshToken);
public sealed record VerifyCodeBody(bool Ok, string? Note);
public sealed record StatusBody(ProductStatus Status);
public sealed record TallerImportBody(string AutoclientId);

/// <summary>Rutas de la API. Cada una llama a un caso de uso; los permisos los revisa el servicio.</summary>
public static class Endpoints
{
    private const string RefreshCookie = "as_refresh";

    public static void MapAutoStock(this WebApplication app)
    {
        var api = app.MapGroup("/api");
        MapAuth(api.MapGroup("/auth").WithTags("Sesión"));
        MapPublic(api.MapGroup("/public").WithTags("Documentos públicos").AllowAnonymous().RequireRateLimiting("public"));
        // Fotos de repuestos: se piden desde <img>, sin sesión; el id no se adivina y no cambian nunca
        api.MapGet("/photos/{id:guid}", async (Guid id, string? size, PhotoService s, HttpContext http, CancellationToken ct) =>
        {
            var f = await s.FileAsync(id, size == "thumb", ct);
            if (f is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(f.Data, f.ContentType);
        }).AllowAnonymous().RequireRateLimiting("photos").WithTags("Catálogo");

        var staff = api.MapGroup("").RequireAuthorization("staff");
        MapPlatform(staff.MapGroup("/platform").WithTags("Panel de control"));
        MapUsers(staff.MapGroup("/users").WithTags("Usuarios"));
        MapSettings(staff.MapGroup("/settings").WithTags("Configuración"));
        MapCatalog(staff.MapGroup("/catalog").WithTags("Catálogo"));
        MapInventory(staff.MapGroup("/inventory").WithTags("Bodega"));
        MapCounts(staff.MapGroup("/counts").WithTags("Conteos"));
        MapClients(staff.MapGroup("/clients").WithTags("Clientes"));
        MapSales(staff.MapGroup("/sales").WithTags("Ventas"));
        MapSpecialOrders(staff.MapGroup("/special-orders").WithTags("Pedidos especiales"));
        MapReturns(staff.MapGroup("/returns").WithTags("Devoluciones"));
        MapPurchasing(staff.MapGroup("/purchasing").WithTags("Compras"));
        MapCash(staff.MapGroup("/cash").WithTags("Caja"));
        MapWorkshop(staff.MapGroup("/workshop").WithTags("Taller"));
        MapApprovals(staff.MapGroup("/approvals").WithTags("Aprobaciones"));
        staff.MapGet("/history", (HistoryService s, string? area, DateTimeOffset? from, DateTimeOffset? to, string? q, int? take, CancellationToken ct) =>
            s.ListAsync(area, from, to, q, take ?? 200, ct)).WithTags("Historial");
        staff.MapGet("/dashboard", (DashboardService s, CancellationToken ct) => s.GetAsync(ct)).WithTags("Panel");

        MapIntegration(api.MapGroup("/integrations/autoclient").WithTags("AutoClient").RequireAuthorization("autoclient"));
    }

    // ---- Panel de control (superadmin) -------------------------------------------------------

    private static void MapPlatform(RouteGroupBuilder g)
    {
        g.MapGet("/tenants", (PlatformService s, CancellationToken ct) => s.ListAsync(ct));
        g.MapPost("/tenants", (TenantInput input, PlatformService s, CancellationToken ct) => s.CreateAsync(input, ct));
        g.MapPatch("/tenants/{id:guid}", (Guid id, TenantPatch patch, PlatformService s, CancellationToken ct) => s.UpdateAsync(id, patch, ct));
        g.MapGet("/tenants/{id:guid}/users", (Guid id, PlatformService s, CancellationToken ct) => s.UsersAsync(id, ct));
        g.MapPost("/tenants/{id:guid}/users", (Guid id, PlatformUserInput input, PlatformService s, CancellationToken ct) => s.CreateUserAsync(id, input, ct));
        g.MapPatch("/tenants/{id:guid}/users/{userId:guid}", (Guid id, Guid userId, PlatformUserPatch patch, PlatformService s, CancellationToken ct) =>
            s.UpdateUserAsync(id, userId, patch, ct));
        g.MapDelete("/tenants/{id:guid}/users/{userId:guid}", async (Guid id, Guid userId, PlatformService s, CancellationToken ct) =>
        {
            await s.DeleteUserAsync(id, userId, ct);
            return Results.NoContent();
        });
    }

    // ---- Sesión ---------------------------------------------------------------------------

    private static void MapAuth(RouteGroupBuilder g)
    {
        g.MapPost("/login", async (LoginInput input, IdentityService s, HttpContext http, CancellationToken ct) =>
            Issue(http, await s.LoginAsync(input, Ip(http), Agent(http), ct))).RequireRateLimiting("login").AllowAnonymous();
        g.MapPost("/otp", async (OtpInput input, IdentityService s, HttpContext http, CancellationToken ct) =>
            Issue(http, await s.VerifyOtpAsync(input, Ip(http), Agent(http), ct))).RequireRateLimiting("login").AllowAnonymous();
        g.MapPost("/support/login", async (LoginInput input, IdentityService s, HttpContext http, CancellationToken ct) =>
            Issue(http, await s.SupportLoginAsync(input, Ip(http), Agent(http), ct))).RequireRateLimiting("login").AllowAnonymous();
        g.MapPost("/refresh", async (RefreshBody? body, IdentityService s, HttpContext http, CancellationToken ct) =>
        {
            var token = body?.RefreshToken ?? http.Request.Cookies[RefreshCookie];
            if (string.IsNullOrEmpty(token)) return Results.Unauthorized();
            return Issue(http, await s.RefreshAsync(token, Ip(http), Agent(http), ct));
        }).AllowAnonymous();
        g.MapPost("/logout", async (RefreshBody? body, IdentityService s, HttpContext http, CancellationToken ct) =>
        {
            await s.LogoutAsync(body?.RefreshToken ?? http.Request.Cookies[RefreshCookie], ct);
            http.Response.Cookies.Delete(RefreshCookie, CookieOpts());
            return Results.NoContent();
        }).AllowAnonymous();
        g.MapPost("/logout-all", async (IdentityService s, CancellationToken ct) => { await s.LogoutEverywhereAsync(ct); return Results.NoContent(); })
            .RequireAuthorization("staff");
        g.MapGet("/me", (IdentityService s, CancellationToken ct) => s.MeAsync(ct)).RequireAuthorization("staff");
        g.MapPost("/password", async (ChangePasswordInput input, IdentityService s, CancellationToken ct) => { await s.ChangePasswordAsync(input, ct); return Results.NoContent(); })
            .RequireAuthorization("staff");
        g.MapPost("/password/set", async (SetPasswordInput input, IdentityService s, CancellationToken ct) => { await s.SetPasswordAsync(input, ct); return Results.NoContent(); })
            .RequireRateLimiting("login").AllowAnonymous();
    }

    /// <summary>El refresh viaja en cookie HttpOnly; el cuerpo no lo repite.</summary>
    private static IResult Issue(HttpContext http, AuthResult r)
    {
        if (r.RefreshToken is { } rt)
            http.Response.Cookies.Append(RefreshCookie, rt, CookieOpts(DateTimeOffset.UtcNow.AddDays(14)));
        return Results.Ok(r with { RefreshToken = null });
    }

    private static CookieOptions CookieOpts(DateTimeOffset? expires = null) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.None, Path = "/api/auth", Expires = expires,
    };

    private static string? Ip(HttpContext h) => h.Connection.RemoteIpAddress?.ToString();
    private static string? Agent(HttpContext h) => h.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua[..Math.Min(ua.Length, 300)] : null;

    // ---- Documentos públicos (enlace que recibe el cliente) -----------------------------------

    // Se muestra en la página (inline) salvo que se pida descargar; el nombre del archivo va igual
    private static IResult PdfResult(HttpContext http, byte[] pdf, string number, bool download)
    {
        http.Response.Headers.ContentDisposition = $"{(download ? "attachment" : "inline")}; filename=\"{number}.pdf\"";
        return Results.File(pdf, "application/pdf");
    }

    private static async Task<byte[]> Bytes(IFormFile f, CancellationToken ct)
    {
        using var ms = new MemoryStream((int)f.Length);
        await f.CopyToAsync(ms, ct);
        return ms.ToArray();
    }

    private static void MapPublic(RouteGroupBuilder g)
    {
        g.MapGet("/quotes/{token}", (string token, bool? preview, PublicDocuments s, CancellationToken ct) => s.QuoteAsync(token, preview == true, ct));
        g.MapGet("/quotes/{token}/pdf", async (string token, bool? preview, bool? download, PublicDocuments s, HttpContext http, CancellationToken ct) =>
        {
            var sheet = await s.QuoteAsync(token, preview == true, ct);
            return PdfResult(http, s.Pdf(sheet), sheet.Number, download == true);
        });
        g.MapGet("/invoices/{token}", (string token, bool? preview, PublicDocuments s, CancellationToken ct) => s.InvoiceAsync(token, preview == true, ct));
        g.MapGet("/invoices/{token}/pdf", async (string token, bool? preview, bool? download, PublicDocuments s, HttpContext http, CancellationToken ct) =>
        {
            var sheet = await s.InvoiceAsync(token, preview == true, ct);
            return PdfResult(http, s.Pdf(sheet), sheet.Number, download == true);
        });
    }

    // ---- Usuarios y configuración -------------------------------------------------------------

    private static void MapUsers(RouteGroupBuilder g)
    {
        g.MapGet("", (IdentityService s, CancellationToken ct) => s.UsersAsync(ct));
        g.MapPost("", (UserInput input, IdentityService s, CancellationToken ct) => s.CreateUserAsync(input, ct)).Idempotent(false);
        g.MapPatch("/{id:guid}", (Guid id, UserPatch patch, IdentityService s, CancellationToken ct) => s.UpdateUserAsync(id, patch, ct));
        g.MapPost("/{id:guid}/reset-password", async (Guid id, IdentityService s, CancellationToken ct) => { await s.ResetPasswordAsync(id, ct); return Results.NoContent(); });
        g.MapGet("/access-log", (IdentityService s, int? take, CancellationToken ct) => s.AccessLogAsync(take ?? 50, ct));
    }

    private static void MapSettings(RouteGroupBuilder g)
    {
        g.MapGet("", (SettingsService s, CancellationToken ct) => s.GetAsync(ct));
        g.MapPut("/business", (BusinessDto input, SettingsService s, CancellationToken ct) => s.SetBusinessAsync(input, ct));
        g.MapPut("/billing", (BillingDto input, SettingsService s, CancellationToken ct) => s.SetBillingAsync(input, ct));
        g.MapPut("/rules", (RulesDto input, SettingsService s, CancellationToken ct) => s.SetRulesAsync(input, ct));
        g.MapPost("/zones", (ZoneInput input, SettingsService s, CancellationToken ct) => s.AddZoneAsync(input, ct));
        g.MapPut("/zones/{code}", (string code, ZoneDto input, SettingsService s, CancellationToken ct) => s.SetZoneAsync(code, input, ct));
        g.MapDelete("/zones/{code}", (string code, SettingsService s, CancellationToken ct) => s.RemoveZoneAsync(code, ct));
        g.MapPost("/zones/reset", (SettingsService s, CancellationToken ct) => s.ResetPlacesAsync(ct));
        g.MapPost("/shelves", (ShelfInput input, SettingsService s, CancellationToken ct) => s.AddShelfAsync(input, ct));
        g.MapPut("/shelves/{code}", (string code, ShelfPatch body, SettingsService s, CancellationToken ct) => s.SetShelfAsync(code, body, ct));
        g.MapDelete("/shelves/{code}", (string code, SettingsService s, CancellationToken ct) => s.RemoveShelfAsync(code, ct));
    }

    // ---- Catálogo -----------------------------------------------------------------------------

    private static void MapCatalog(RouteGroupBuilder g)
    {
        g.MapGet("/categories", (CatalogService s, CancellationToken ct) => s.CategoriesAsync(ct));
        g.MapPut("/categories", (CategoryInput input, CatalogService s, CancellationToken ct) => s.SaveCategoryAsync(input, ct));
        g.MapPut("/categories/{id}/subs", (string id, SubcategoryInput input, CatalogService s, CancellationToken ct) => s.SaveSubcategoryAsync(id, input, ct));
        g.MapPut("/categories/{id}/fields", (string id, FieldsInput input, CatalogService s, CancellationToken ct) => s.SetFieldsAsync(id, null, input, ct));
        g.MapPut("/categories/{id}/subs/{sub}/fields", (string id, string sub, FieldsInput input, CatalogService s, CancellationToken ct) => s.SetFieldsAsync(id, sub, input, ct));
        g.MapGet("/sale-units", (CatalogService s, CancellationToken ct) => s.SaleUnitsAsync(ct));
        g.MapPost("/sale-units", (SaleUnitDto input, CatalogService s, CancellationToken ct) => s.AddSaleUnitAsync(input, ct));
        g.MapGet("/vehicles", (CatalogService s, CancellationToken ct) => s.VehiclesAsync(ct));

        g.MapGet("/products", (CatalogService s, string? q, string? category, bool? all, int? skip, int? take, CancellationToken ct) =>
            s.SearchAsync(q, category, all != true, skip ?? 0, take ?? 50, ct));
        g.MapGet("/products/full", (CatalogService s, CancellationToken ct) => s.AllAsync(ct));
        g.MapGet("/products/{id:guid}", (Guid id, CatalogService s, CancellationToken ct) => s.GetAsync(id, ct));
        g.MapPost("/products", (ProductInput input, CatalogService s, CancellationToken ct) => s.CreateAsync(input, ct)).Idempotent();
        g.MapPut("/products/{id:guid}", (Guid id, ProductInput input, CatalogService s, CancellationToken ct) => s.UpdateAsync(id, input, ct));
        g.MapPut("/products/{id:guid}/status", (Guid id, StatusBody body, CatalogService s, CancellationToken ct) => s.SetStatusAsync(id, body.Status, ct));
        g.MapPost("/products/{id:guid}/codes", (Guid id, CodeInput input, CatalogService s, CancellationToken ct) => s.AddCodeAsync(id, input, ct));
        g.MapDelete("/products/{id:guid}/codes/{codeId:guid}", (Guid id, Guid codeId, CatalogService s, CancellationToken ct) => s.RemoveCodeAsync(id, codeId, ct));
        g.MapPost("/products/{id:guid}/codes/{codeId:guid}/verify", (Guid id, Guid codeId, VerifyCodeBody b, CatalogService s, CancellationToken ct) =>
            s.VerifyCodeAsync(id, codeId, b.Ok, b.Note, ct));
        g.MapPost("/products/{id:guid}/compat", (Guid id, CompatInput input, CatalogService s, CancellationToken ct) => s.ProposeCompatAsync(id, input, ct));
        g.MapGet("/lost-demand", (CatalogService s, CancellationToken ct) => s.LostDemandAsync(ct));

        // Carga inicial desde Excel (CSV). ?apply=false solo valida y muestra los errores por fila.
        g.MapGet("/import/template", () => Results.File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(ImportService.Template())).ToArray(),
            "text/csv", "plantilla-inventario.csv"));
        g.MapPost("/import", async (IFormFile file, bool? apply, ImportService s, CancellationToken ct) =>
        {
            await using var stream = file.OpenReadStream();
            return await s.ImportAsync(stream, apply == true, ct);
        }).DisableAntiforgery();
        g.MapGet("/products/{id:guid}/photos", (Guid id, PhotoService s, CancellationToken ct) => s.ListAsync(id, ct));
        g.MapPost("/products/{id:guid}/photos", async (Guid id, IFormFile file, IFormFile? thumb, PhotoService s, CancellationToken ct) =>
        {
            if (file.Length > ProductPhoto.MaxBytes) throw Rule.Invalid("foto.grande", "La imagen pesa más de 3 MB.");
            return await s.AddAsync(id, await Bytes(file, ct), thumb is null || thumb.Length > ProductPhoto.MaxThumbBytes ? null : await Bytes(thumb, ct), ct);
        }).DisableAntiforgery();
        g.MapPut("/products/{id:guid}/photos/{photo:guid}/main", (Guid id, Guid photo, PhotoService s, CancellationToken ct) => s.MakeMainAsync(id, photo, ct));
        g.MapDelete("/products/{id:guid}/photos/{photo:guid}", (Guid id, Guid photo, PhotoService s, CancellationToken ct) => s.RemoveAsync(id, photo, ct));
        g.MapPost("/lost-demand", (LostDemandInput input, CatalogService s, CancellationToken ct) => s.AddLostDemandAsync(input, ct));

        // Asistente de carga de inventario: el front lee el Excel y manda el plan ya resuelto
        g.MapGet("/loads", (InitialLoadService s, CancellationToken ct) => s.ListAsync(ct));
        g.MapPost("/loads/check", (LoadPlan plan, InitialLoadService s, CancellationToken ct) => s.CheckAsync(plan, ct));
        g.MapPost("/loads", (LoadPlan plan, InitialLoadService s, CancellationToken ct) => s.ApplyAsync(plan, ct)).Idempotent();
        g.MapPost("/loads/{id:guid}/undo", (Guid id, InitialLoadService s, CancellationToken ct) => s.UndoAsync(id, ct)).Idempotent(false);
    }

    // ---- Bodega -------------------------------------------------------------------------------

    private static void MapInventory(RouteGroupBuilder g)
    {
        g.MapGet("/stock", (InventoryService s, CancellationToken ct) => s.AllStockAsync(ct));
        g.MapGet("/stock/{productId:guid}", (Guid productId, InventoryService s, CancellationToken ct) => s.GetStockAsync(productId, ct));
        g.MapGet("/movements", (InventoryService s, Guid? productId, string? reference, int? skip, int? take, CancellationToken ct) =>
            s.MovementsAsync(productId, reference, skip ?? 0, take ?? 100, ct));
        g.MapGet("/units/{code}/history", (string code, InventoryService s, CancellationToken ct) => s.UnitHistoryAsync(code, ct));
        g.MapPost("/transfer", (TransferInput input, InventoryService s, CancellationToken ct) => s.TransferAsync(input, ct)).Idempotent();
        g.MapPost("/units/{code}/quarantine", async (string code, UnitQuarantineInput input, InventoryService s, CancellationToken ct) => { await s.UnitQuarantineAsync(code, input, ct); return Results.NoContent(); });
        g.MapPost("/units/{code}/release", async (string code, UnitReleaseInput input, InventoryService s, CancellationToken ct) => { await s.UnitReleaseAsync(code, input, ct); return Results.NoContent(); });
        g.MapPost("/units/{code}/claim", async (string code, UnitClaimInput input, InventoryService s, CancellationToken ct) => { await s.UnitClaimAsync(code, input, ct); return Results.NoContent(); });
        g.MapPut("/units/{code}/serial", async (string code, UnitSerialInput input, InventoryService s, CancellationToken ct) => { await s.UnitSerialAsync(code, input, ct); return Results.NoContent(); });
        g.MapPut("/units/{code}/pack", async (string code, UnitPackInput input, InventoryService s, CancellationToken ct) => { await s.UnitPackAsync(code, input, ct); return Results.NoContent(); });
        g.MapPost("/initial-stock", (InitialStockInput input, InventoryService s, CancellationToken ct) => s.InitialStockAsync(input, ct)).Idempotent();
        g.MapGet("/adjustments", (InventoryService s, AdjustmentStatus? status, CancellationToken ct) => s.AdjustmentsAsync(status, ct));
        g.MapPost("/adjustments", (AdjustmentInput input, InventoryService s, CancellationToken ct) => s.RequestAdjustmentAsync(input, ct)).Idempotent();
    }

    private static void MapCounts(RouteGroupBuilder g)
    {
        g.MapGet("", (CountService s, CancellationToken ct) => s.ListAsync(ct));
        g.MapGet("/{id:guid}", (Guid id, CountService s, CancellationToken ct) => s.GetAsync(id, ct));
        g.MapPost("", (StartCountInput input, CountService s, CancellationToken ct) => s.StartAsync(input, ct)).Idempotent();
        g.MapPut("/{id:guid}/lines/{index:int}", (Guid id, int index, CountLineInput input, CountService s, CancellationToken ct) => s.SetLineAsync(id, index, input, ct));
        g.MapPost("/{id:guid}/lines", (Guid id, AddCountLineInput input, CountService s, CancellationToken ct) => s.AddLineAsync(id, input, ct));
        g.MapPost("/{id:guid}/cancel", async (Guid id, CountService s, CancellationToken ct) => { await s.CancelAsync(id, ct); return Results.NoContent(); });
        g.MapPost("/{id:guid}/close", (Guid id, CloseCountInput input, CountService s, CancellationToken ct) => s.CloseAsync(id, input, ct)).Idempotent();
    }

    // ---- Clientes y ventas --------------------------------------------------------------------

    private static void MapClients(RouteGroupBuilder g)
    {
        g.MapGet("", (ClientService s, string? q, int? skip, int? take, CancellationToken ct) => s.SearchAsync(q, skip ?? 0, take ?? 30, ct));
        g.MapGet("/{id:guid}", (Guid id, ClientService s, CancellationToken ct) => s.GetAsync(id, ct));
        g.MapPost("", (ClientInput input, ClientService s, CancellationToken ct) => s.CreateAsync(input, ct)).Idempotent();
        g.MapPut("/{id:guid}", (Guid id, ClientInput input, ClientService s, CancellationToken ct) => s.UpdateAsync(id, input, ct));
        g.MapPost("/{id:guid}/vehicles", (Guid id, VehicleInput input, ClientService s, CancellationToken ct) => s.AddVehicleAsync(id, input, ct));
        g.MapGet("/{id:guid}/balance", (Guid id, ClientService s, CancellationToken ct) => s.BalanceAsync(id, ct));
        g.MapGet("/taller", (ClientService s, string q, CancellationToken ct) => s.SearchTallerAsync(q, ct));
        g.MapPost("/taller/import", (TallerImportBody body, ClientService s, CancellationToken ct) => s.ImportFromTallerAsync(body.AutoclientId, ct)).Idempotent(false);
    }

    private static void MapSales(RouteGroupBuilder g)
    {
        g.MapGet("", (SalesService s, SaleStatus? status, string? q, int? skip, int? take, CancellationToken ct) => s.ListAsync(status, q, skip ?? 0, take ?? 50, ct));
        g.MapGet("/full", (SalesService s, int? days, CancellationToken ct) => s.FullListAsync(days ?? 120, ct));
        g.MapGet("/{id:guid}", (Guid id, SalesService s, CancellationToken ct) => s.GetAsync(id, ct));
        g.MapPost("", (SaveQuoteInput input, SalesService s, CancellationToken ct) => s.CreateAsync(input, ct)).Idempotent();
        g.MapPut("/{id:guid}", (Guid id, SaveQuoteInput input, SalesService s, CancellationToken ct) => s.UpdateAsync(id, input, ct));
        g.MapPost("/{id:guid}/send", (Guid id, SendInput input, SalesService s, CancellationToken ct) => s.SendAsync(id, input, ct));
        g.MapPost("/{id:guid}/approve", (Guid id, SalesService s, CancellationToken ct) => s.ApproveAsync(id, ct)).Idempotent();
        g.MapPost("/{id:guid}/reject", (Guid id, RejectInput input, SalesService s, CancellationToken ct) => s.RejectAsync(id, input, ct));
        g.MapPost("/{id:guid}/charge", (Guid id, ChargeInput input, SalesService s, CancellationToken ct) => s.ChargeAsync(id, input, ct)).Idempotent();
        g.MapPost("/{id:guid}/payments/verify", (Guid id, SalesService s, CancellationToken ct) => s.VerifyPaymentsAsync(id, ct));
        g.MapPost("/{id:guid}/payments/reject", (Guid id, SalesService s, CancellationToken ct) => s.RejectPaymentsAsync(id, ct));
        g.MapPost("/{id:guid}/deliver", (Guid id, DeliverInput input, SalesService s, CancellationToken ct) => s.DeliverAsync(id, input, ct)).Idempotent();
        g.MapPost("/{id:guid}/invoice/send", (Guid id, SendInput input, SalesService s, CancellationToken ct) => s.SendInvoiceAsync(id, input, ct));
    }

    private static void MapSpecialOrders(RouteGroupBuilder g)
    {
        g.MapGet("", (SpecialOrderService s, CancellationToken ct) => s.ListAsync(ct));
        g.MapPost("", (SpecialOrderInput input, SpecialOrderService s, CancellationToken ct) => s.CreateAsync(input, ct)).Idempotent();
        g.MapPost("/{id:guid}/payments", (Guid id, PaymentInput input, SpecialOrderService s, CancellationToken ct) => s.PayAsync(id, input, ct)).Idempotent();
        g.MapPost("/{id:guid}/advance", (Guid id, SpecialOrderService s, CancellationToken ct) => s.AdvanceAsync(id, ct));
        g.MapPost("/{id:guid}/notify", (Guid id, SpecialOrderService s, CancellationToken ct) => s.NotifyAsync(id, ct));
    }

    private static void MapReturns(RouteGroupBuilder g)
    {
        g.MapGet("", (ReturnService s, CancellationToken ct) => s.ListAsync(ct));
        g.MapGet("/{id:guid}", (Guid id, ReturnService s, CancellationToken ct) => s.GetAsync(id, ct));
        g.MapPost("", (AddReturnInput input, ReturnService s, CancellationToken ct) => s.AddAsync(input, ct)).Idempotent();
        g.MapPost("/{id:guid}/resolve", (Guid id, ResolveClientInput input, ReturnService s, CancellationToken ct) => s.ResolveClientAsync(id, input, ct)).Idempotent();
        g.MapPost("/{id:guid}/verify", (Guid id, VerifyReturnInput input, ReturnService s, CancellationToken ct) => s.VerifyAsync(id, input, ct)).Idempotent();
        g.MapPost("/{id:guid}/credit", (Guid id, CreditRequestInput input, ReturnService s, CancellationToken ct) => s.RequestCreditAsync(id, input, ct)).Idempotent();
        g.MapGet("/claims", (ReturnService s, CancellationToken ct) => s.ClaimsAsync(ct));
        g.MapPost("/claims", (ClaimInput input, ReturnService s, CancellationToken ct) => s.AddClaimAsync(input, ct)).Idempotent();
        g.MapPost("/claims/{id:guid}/send", (Guid id, ReturnService s, CancellationToken ct) => s.SendClaimAsync(id, ct));
        g.MapPost("/claims/{id:guid}/answer", (Guid id, ClaimAnswerInput input, ReturnService s, CancellationToken ct) => s.AnswerClaimAsync(id, input, ct));
    }

    // ---- Compras, caja, Taller y aprobaciones ---------------------------------------------------

    private static void MapPurchasing(RouteGroupBuilder g)
    {
        g.MapGet("/suppliers", (PurchaseService s, CancellationToken ct) => s.SuppliersAsync(ct));
        g.MapPost("/suppliers", (SupplierInput input, PurchaseService s, CancellationToken ct) => s.SaveSupplierAsync(null, input, ct)).Idempotent();
        g.MapPut("/suppliers/{id:guid}", (Guid id, SupplierInput input, PurchaseService s, CancellationToken ct) => s.SaveSupplierAsync(id, input, ct));
        g.MapGet("/orders", (PurchaseService s, PurchaseStatus? status, CancellationToken ct) => s.ListAsync(status, ct));
        g.MapGet("/orders/{id:guid}", (Guid id, PurchaseService s, CancellationToken ct) => s.GetAsync(id, ct));
        g.MapPost("/orders", (PurchaseInput input, PurchaseService s, CancellationToken ct) => s.CreateAsync(input, ct)).Idempotent();
        g.MapPost("/orders/{id:guid}/send", (Guid id, PurchaseService s, CancellationToken ct) => s.SendAsync(id, ct));
        g.MapPost("/orders/{id:guid}/receive", (Guid id, ReceiveInput input, PurchaseService s, CancellationToken ct) => s.ReceiveAsync(id, input, ct)).Idempotent();
    }

    private static void MapCash(RouteGroupBuilder g)
    {
        g.MapGet("/current", async (CashService s, CancellationToken ct) => await s.CurrentAsync(ct) is { } c ? Results.Ok(c) : Results.NoContent());
        g.MapGet("/sessions", (CashService s, int? take, CancellationToken ct) => s.HistoryAsync(take ?? 30, ct));
        g.MapPost("/open", (OpenCashInput input, CashService s, CancellationToken ct) => s.OpenAsync(input, ct)).Idempotent();
        g.MapPost("/moves", (CashMoveInput input, CashService s, CancellationToken ct) => s.AddMoveAsync(input, ct)).Idempotent();
        g.MapPost("/close", (CloseCashInput input, CashService s, CancellationToken ct) => s.CloseAsync(input, ct)).Idempotent();
        g.MapGet("/expenses", (CashService s, CancellationToken ct) => s.ExpensesAsync(ct));
        g.MapPost("/expenses", (ExpenseInput input, CashService s, CancellationToken ct) => s.AddExpenseAsync(input, ct)).Idempotent();
        g.MapPost("/expenses/{id:guid}/pay", (Guid id, CashService s, CancellationToken ct) => s.PayExpenseAsync(id, ct)).Idempotent();
    }

    private static void MapWorkshop(RouteGroupBuilder g)
    {
        g.MapGet("/requests", (WorkshopService s, string? workOrder, CancellationToken ct) => s.ListAsync(workOrder, ct));
        g.MapPost("/requests", (PartRequestInput input, WorkshopService s, CancellationToken ct) => s.CreateAsync(input, ct)).Idempotent();
        g.MapPost("/requests/{id:guid}/reserve", (Guid id, WorkshopService s, CancellationToken ct) => s.ReserveAsync(id, ct)).Idempotent();
        g.MapPost("/requests/{id:guid}/deliver", (Guid id, WorkshopDeliverInput input, WorkshopService s, CancellationToken ct) => s.DeliverAsync(id, input, ct)).Idempotent();
        g.MapPost("/requests/{id:guid}/install", (Guid id, WorkshopService s, CancellationToken ct) => s.InstallAsync(id, ct));
        g.MapPost("/requests/{id:guid}/return", (Guid id, WorkshopService s, CancellationToken ct) => s.ReturnAsync(id, ct)).Idempotent();
    }

    private static void MapApprovals(RouteGroupBuilder g)
    {
        g.MapGet("", (ApprovalService s, ApprovalStatus? status, CancellationToken ct) => s.ListAsync(status, ct));
        g.MapGet("/count", async (ApprovalService s, CancellationToken ct) => new { pending = await s.PendingCountAsync(ct) });
        g.MapPost("/{id:guid}/decide", (Guid id, DecideInput input, ApprovalService s, CancellationToken ct) => s.DecideAsync(id, input, ct)).Idempotent();
    }

    // ---- AutoClient (sistema a sistema, con X-Api-Key) -----------------------------------------

    /// <summary>
    /// AutoClient consulta piezas (sin costos) y pide piezas para una orden del Taller. Los cobros del
    /// Taller se quedan en AutoClient: aquí no entra dinero del Taller.
    /// </summary>
    private static void MapIntegration(RouteGroupBuilder g)
    {
        g.MapGet("/parts", (CatalogService s, string? q, int? take, CancellationToken ct) => s.SearchAsync(q, null, true, 0, take ?? 20, ct));
        g.MapGet("/parts/{id:guid}", (Guid id, CatalogService s, CancellationToken ct) => s.GetAsync(id, ct));
        g.MapGet("/requests", (WorkshopService s, string workOrder, CancellationToken ct) => s.ListAsync(workOrder, ct));
        g.MapPost("/requests", (PartRequestInput input, WorkshopService s, CancellationToken ct) => s.CreateAsync(input, ct)).Idempotent();
    }
}
