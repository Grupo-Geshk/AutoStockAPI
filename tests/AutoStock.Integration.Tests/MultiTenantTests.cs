using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AutoStock.Application.Catalog;
using AutoStock.Application.Common;
using AutoStock.Application.Identity;
using AutoStock.Application.Platform;
using AutoStock.Application.Purchasing;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Platform;

namespace AutoStock.Integration.Tests;

/// <summary>Varios autorepuestos en la misma base: cada uno ve solo lo suyo; el superadmin los administra.</summary>
[Collection("api")]
public sealed class MultiTenantTests(ApiFixture api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ProductInput Product(string name) => new(
        name, "Marca T", false, "motor", null, "Unidad", null, null, 5, 10, 0, false, false, null, "A-01-1",
        JsonDocument.Parse("{}").RootElement, null, null, null);

    private static async Task<T> Send<T>(HttpClient http, HttpMethod method, string url, object body)
    {
        using var req = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json.Options) };
        using var res = await http.SendAsync(req, Ct);
        var text = await res.Content.ReadAsStringAsync(Ct);
        Assert.True(res.IsSuccessStatusCode, $"{url} → {(int)res.StatusCode}: {text}");
        return JsonSerializer.Deserialize<T>(text, Json.Options)!;
    }

    private async Task<TenantDto> NewTenant(HttpClient sup, string name) =>
        await sup.PostOk<TenantDto>("/api/platform/tenants",
            new TenantInput(name, "Admin " + name, $"{Guid.NewGuid():N}@local.test", "Clave-Local-2026", null), idempotent: false);

    [Fact]
    public async Task Cada_local_ve_solo_sus_datos_y_tiene_su_propia_numeracion()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var sup = await api.SuperadminAsync();
        var norte = await NewTenant(sup, "Local Norte " + Guid.NewGuid().ToString("N")[..6]);
        var sur = await NewTenant(sup, "Local Sur " + Guid.NewGuid().ToString("N")[..6]);
        var a = await api.ClientAsAsync(Role.Admin, "Admin Norte", norte.Id);
        var b = await api.ClientAsAsync(Role.Admin, "Admin Sur", sur.Id);

        // Cada local arranca con su configuración, categorías y numeración
        var pa = await a.PostOk<ProductDto>("/api/catalog/products", Product("Filtro Norte"));
        var pb = await b.PostOk<ProductDto>("/api/catalog/products", Product("Filtro Sur"));
        Assert.Equal(pa.Key, pb.Key);

        var listA = await a.GetOk<List<ProductDto>>("/api/catalog/products/full");
        var listB = await b.GetOk<List<ProductDto>>("/api/catalog/products/full");
        Assert.Equal(["Filtro Norte"], listA.Select(p => p.Name));
        Assert.Equal(["Filtro Sur"], listB.Select(p => p.Name));

        // Una pieza de otro local no existe para mí
        using var res = await b.GetAsync($"/api/catalog/products/{pa.Id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);

        // Los usuarios y la configuración también son de cada local
        var usersA = await a.GetOk<List<UserDto>>("/api/users");
        Assert.DoesNotContain(usersA, u => u.FullName == "Admin Sur");
        var settingsB = await b.GetOk<JsonElement>("/api/settings");
        Assert.Equal(sur.Name, settingsB.GetProperty("business").GetProperty("tradeName").GetString());
    }

    [Fact]
    public async Task El_superadmin_crea_usuarios_con_contraseña_y_entran_a_su_local()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var sup = await api.SuperadminAsync();
        var t = await NewTenant(sup, "Local Demo " + Guid.NewGuid().ToString("N")[..6]);
        var mail = $"{Guid.NewGuid():N}@demo.test";
        var u = await sup.PostOk<UserDto>($"/api/platform/tenants/{t.Id}/users",
            new PlatformUserInput("Secretaria Demo", mail, Role.Secretaria, "Clave-Secre-2026", null, null), idempotent: false);
        Assert.True(u.HasPassword);
        Assert.Equal(2, (await sup.GetOk<List<UserDto>>($"/api/platform/tenants/{t.Id}/users")).Count);

        var anon = api.Factory.CreateClient();
        var login = await anon.PostOk<AuthResult>("/api/auth/login", new LoginInput(mail, "Clave-Secre-2026", null), idempotent: false);
        Assert.Equal(t.Name, login.Me!.Local);

        // Contraseña nueva puesta por el superadmin: la vieja deja de servir
        await Send<UserDto>(sup, HttpMethod.Patch, $"/api/platform/tenants/{t.Id}/users/{u.Id}", new PlatformUserPatch(null, null, null, null, "Otra-Clave-2026", null, null));
        Assert.Equal(401, (await anon.PostError("/api/auth/login", new LoginInput(mail, "Clave-Secre-2026", null))).Status);

        // Suspendido: nadie del local entra (con la contraseña nueva, que es la correcta)
        await Send<TenantDto>(sup, HttpMethod.Patch, $"/api/platform/tenants/{t.Id}", new TenantPatch(null, TenantStatus.Suspendido, null));
        Assert.Equal("local.suspendido", (await anon.PostError("/api/auth/login", new LoginInput(mail, "Otra-Clave-2026", null))).Code);
        var back = await Send<TenantDto>(sup, HttpMethod.Patch, $"/api/platform/tenants/{t.Id}", new TenantPatch(null, TenantStatus.Activo, null));
        Assert.Equal(TenantStatus.Activo, back.Status);
    }

    [Fact]
    public async Task El_correo_es_unico_en_todo_el_sistema_y_el_panel_es_solo_del_superadmin()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var sup = await api.SuperadminAsync();
        var t = await NewTenant(sup, "Local Correo " + Guid.NewGuid().ToString("N")[..6]);
        var admin = await api.ClientAsAsync(Role.Admin, "Admin principal");
        var mine = await admin.PostOk<UserDto>("/api/users", new UserInput("Mecánico X", $"{Guid.NewGuid():N}@x.test", Role.Mecanico, null, null), idempotent: false);

        var dup = await sup.PostError($"/api/platform/tenants/{t.Id}/users", new PlatformUserInput("Otro", mine.Email, Role.Mecanico, "Clave-Otro-2026", null, null));
        Assert.Equal("usuario.duplicado", dup.Code);

        using var res = await admin.GetAsync("/api/platform/tenants", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        var list = await sup.GetOk<List<TenantDto>>("/api/platform/tenants");
        Assert.Contains(list, x => x.IsDefault);
        Assert.Contains(list, x => x.Id == t.Id && x.AdminEmail != null);
    }
}
