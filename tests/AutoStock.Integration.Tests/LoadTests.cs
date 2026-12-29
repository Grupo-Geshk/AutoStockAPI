using System.Net.Http.Json;
using AutoStock.Application.Catalog;
using AutoStock.Application.Common;
using AutoStock.Application.Inventory;
using AutoStock.Application.Settings;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Identity;

namespace AutoStock.Integration.Tests;

/// <summary>Asistente de carga de inventario: el plan ya resuelto entra todo junto y se puede deshacer.</summary>
[Collection("api")]
public sealed class LoadTests(ApiFixture api)
{
    private static string Tag() => Guid.NewGuid().ToString("N")[..6];

    private static LoadProduct New(string name, string cat, string? sub, string unit, decimal? cost, decimal? price, params LoadPlace[] places) =>
        new([2], LoadMode.Crear, null, name, "Marca X", cat, sub, unit, cost, price, 2, null, null, [], [], null, [.. places]);

    [Fact]
    public async Task Crea_configuracion_y_repuestos_y_se_deshace_completo()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Carga");
        var t = Tag();
        var plan = new LoadPlan($"inventario-{t}.xlsx",
            Categories: [new("nuevo:llantas", $"Llantas {t}")],
            Subcategories: [new("nuevo:rin14", "nuevo:llantas", "Rin 14"), new("nuevo:pastillas", "frenos", $"Pastillas cerámicas {t}")],
            Units: [new($"Rollo {t}", true)],
            Shelves: [new("A-41", $"Vitrina {t}"), new("B-41", null)],
            Suppliers: [new("nuevo:prov", $"Repuestos {t}")],
            HideCategories: null,
            Products:
            [
                New($"Llanta 185/65 {t}", "nuevo:llantas", "nuevo:rin14", "Unidad", 40, 65, new LoadPlace("A-41-1", 4), new LoadPlace("B-41", 2)) with { SupplierRef = "nuevo:prov", Oem = [$"LL-{t}"] },
                New($"Pastilla delantera {t}", "frenos", "nuevo:pastillas", "Juego", 12, null, new LoadPlace("A-41-2", 3)),
                New($"Cinta {t}", "nuevo:llantas", null, $"Rollo {t}", 1.5m, 3, new LoadPlace("A-41", 2.5m)),
            ]);

        var r = await admin.PostOk<LoadBatchDto>("/api/catalog/loads", plan);
        Assert.Equal(3, r.Summary.ProductsCreated);
        Assert.Equal(1, r.Summary.Drafts); // la pastilla no tiene precio
        Assert.Equal(11.5m, r.Summary.Units);
        Assert.Equal(1, r.Summary.CategoriesCreated);
        Assert.Equal(2, r.Summary.SubcategoriesCreated);
        Assert.Equal(2, r.Summary.ShelvesCreated);
        Assert.True(r.CanUndo, r.UndoBlockedReason);

        var tire = Assert.Single((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q=Llanta%20185&all=true")).Items, p => p.Name.Contains(t));
        var st = await admin.GetOk<StockDto>($"/api/inventory/stock/{tire.Id}");
        Assert.Equal(4m, st.A);
        Assert.Equal(2m, st.B);
        var cats = await admin.GetOk<List<CategoryDto>>("/api/catalog/categories");
        Assert.Contains(cats, c => c.Name == $"Llantas {t}" && c.Subs.Any(s => s.Name == "Rin 14"));
        var settings = await admin.GetOk<SettingsDto>("/api/settings");
        Assert.Contains(settings.Shelves, s => s.Code == "A-41" && s.Name == $"Vitrina {t}");

        var undone = await admin.PostOk<LoadBatchDto>($"/api/catalog/loads/{r.Id}/undo", new { }, idempotent: false);
        Assert.Equal(ImportStatus.Deshecha, undone.Status);
        Assert.Empty((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);
        cats = await admin.GetOk<List<CategoryDto>>("/api/catalog/categories");
        Assert.DoesNotContain(cats, c => c.Name == $"Llantas {t}");
        Assert.DoesNotContain(cats.Single(c => c.Id == "frenos").Subs, s => s.Name.Contains(t));
        settings = await admin.GetOk<SettingsDto>("/api/settings");
        Assert.DoesNotContain(settings.Shelves, s => s.Code == "A-41");
    }

    [Fact]
    public async Task El_OEM_no_queda_pendiente_en_categorias_que_no_lo_llevan()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin OEM");
        var t = Tag();
        var cats = await admin.GetOk<List<CategoryDto>>("/api/catalog/categories");
        Assert.True(cats.Single(c => c.Id == "quimicos").OemOptional); // refrigerantes y aditivos
        Assert.False(cats.Single(c => c.Id == "frenos").OemOptional);

        var plan = new LoadPlan($"oem-{t}.xlsx", [new("nuevo:x", $"Varios {t}")], null, null, null, null, null,
        [
            New($"Refrigerante {t}", "quimicos", null, "Unidad", 3, 6),
            New($"Pastilla {t}", "frenos", null, "Unidad", 10, 20),
            New($"Otro {t}", "nuevo:x", null, "Unidad", 1, 2),
        ]);
        await admin.PostOk<LoadBatchDto>("/api/catalog/loads", plan);
        async Task<ProductDto> Get(string name)
        {
            var item = Assert.Single((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={Uri.EscapeDataString(name)}&all=true")).Items);
            return await admin.GetOk<ProductDto>($"/api/catalog/products/{item.Id}");
        }
        Assert.False((await Get($"Refrigerante {t}")).OemPending);
        Assert.True((await Get($"Pastilla {t}")).OemPending);
        Assert.True((await Get($"Otro {t}")).OemPending);

        // Marcar la categoría como "sin OEM" libera sus repuestos sin OEM, y desmarcarla los vuelve a pedir
        var mine = (await admin.GetOk<List<CategoryDto>>("/api/catalog/categories")).Single(c => c.Name == $"Varios {t}");
        var put = await admin.PutAsJsonAsync("/api/catalog/categories", new CategoryInput(mine.Id, mine.Name, null, mine.Sort, null, null, true));
        put.EnsureSuccessStatusCode();
        Assert.False((await Get($"Otro {t}")).OemPending);
        (await admin.PutAsJsonAsync("/api/catalog/categories", new CategoryInput(mine.Id, mine.Name, null, mine.Sort, null, null, false))).EnsureSuccessStatusCode();
        Assert.True((await Get($"Otro {t}")).OemPending);

        // Completar el OEM y después el costo (la ficha se guarda entera dos veces): el OEM no se duplica
        var pad = await Get($"Pastilla {t}");
        ProductInput Input(ProductDto d, decimal cost, List<string> oem) => new(d.Name, d.Brand, d.BrandPending, d.CategoryId, d.SubcategoryId, d.SaleUnit, d.UnitSystem, d.Barcode,
            cost, d.Price, d.MinQty, d.IsSpecial, false, d.Note, d.Location, null, oem, [], null);
        (await admin.PutAsJsonAsync($"/api/catalog/products/{pad.Id}", Input(pad, 10, [$"OEM-{t}"]))).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/catalog/products/{pad.Id}", Input(pad, 11, [$"OEM-{t}"]))).EnsureSuccessStatusCode();
        pad = await Get($"Pastilla {t}");
        Assert.Single(pad.Codes, c => c.Code == $"OEM-{t}");
        Assert.False(pad.OemPending);
    }

    [Fact]
    public async Task Con_un_error_no_crea_nada()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Carga Mala");
        var t = Tag();
        var plan = new LoadPlan("malo.xlsx", [new("nuevo:x", $"Categoría {t}")], null, null, null, null, null,
        [
            New($"Bueno {t}", "nuevo:x", null, "Unidad", 1, 2, new LoadPlace("A-01", 1)),
            New($"Decimal {t}", "nuevo:x", null, "Unidad", 1, 2, new LoadPlace("A-01", 1.5m)),
            New($"Cuarentena {t}", "nuevo:x", null, "Unidad", 1, 2, new LoadPlace("C-01", 1)),
        ]);
        var (status, code) = await admin.PostError("/api/catalog/loads", plan);
        Assert.Equal(422, status);
        Assert.Equal("carga.invalida", code);
        Assert.Empty((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);
        Assert.DoesNotContain(await admin.GetOk<List<CategoryDto>>("/api/catalog/categories"), c => c.Name == $"Categoría {t}");
    }

    [Fact]
    public async Task Sumar_a_un_repuesto_existente_y_no_deshacer_si_hay_otra_carga_despues()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Carga Suma");
        var t = Tag();
        var first = await admin.PostOk<LoadBatchDto>("/api/catalog/loads",
            new LoadPlan("uno.csv", null, null, null, null, null, null, [New($"Filtro {t}", "filtros", null, "Unidad", 3, 6, new LoadPlace("A-02", 5))]));
        var filter = Assert.Single((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);

        var second = await admin.PostOk<LoadBatchDto>("/api/catalog/loads", new LoadPlan("dos.csv", null, null, null, null, null, null,
            [new([2], LoadMode.Sumar, filter.Id, filter.Name, null, "filtros", null, "Unidad", 3, 6, null, null, null, null, null, null, [new("A-03", 2)])]));
        Assert.Equal(0, second.Summary.ProductsCreated);
        Assert.Equal(1, second.Summary.StockAdded);
        Assert.Equal(7m, (await admin.GetOk<StockDto>($"/api/inventory/stock/{filter.Id}")).A);

        var list = await admin.GetOk<List<LoadBatchDto>>("/api/catalog/loads");
        var older = list.Single(b => b.Id == first.Id);
        Assert.False(older.CanUndo);
        var (status, _) = await admin.PostError($"/api/catalog/loads/{first.Id}/undo", new { });
        Assert.Equal(409, status);

        // Deshacer la segunda solo quita lo que sumó
        await admin.PostOk<LoadBatchDto>($"/api/catalog/loads/{second.Id}/undo", new { }, idempotent: false);
        Assert.Equal(5m, (await admin.GetOk<StockDto>($"/api/inventory/stock/{filter.Id}")).A);
    }

    [Fact]
    public async Task El_mismo_archivo_no_se_carga_dos_veces_pero_si_despues_de_deshacer()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Carga Doble");
        var t = Tag();
        var plan = new LoadPlan("doble.xlsx", null, null, null, null, null, null, [New($"Correa {t}", "frenos", null, "Unidad", 4, 8, new LoadPlace("A-05", 3))]);
        var first = await admin.PostOk<LoadBatchDto>("/api/catalog/loads", plan);

        // Reintento con otro nombre de archivo y otra clave: lo frena la huella del plan
        var (status, code) = await admin.PostError("/api/catalog/loads", plan with { FileName = "doble (1).xlsx" });
        Assert.Equal(409, status);
        Assert.Equal("carga.repetida", code);
        Assert.Single((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);

        // Deshecha, se puede volver a cargar
        await admin.PostOk<LoadBatchDto>($"/api/catalog/loads/{first.Id}/undo", new { }, idempotent: false);
        await admin.PostOk<LoadBatchDto>("/api/catalog/loads", plan);
        Assert.Single((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);
    }

    [Fact]
    public async Task Un_plan_con_datos_rotos_responde_con_error_y_no_falla()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Carga Rota");
        var t = Tag();
        // Nombres y códigos nulos, unidad que no existe, mismo repuesto existente dos veces
        var bad = new LoadPlan(null!, [new("nuevo:a", null!)], [new("nuevo:s", "no-existe", "Sub")], [new(null!, false)], [new(null!, null)], [new("nuevo:p", null!)], null,
        [
            New(null!, "frenos", null, "Unidad", 1, 2, new LoadPlace(null!, 1)),
            New($"Bien {t}", "frenos", null, "Inventada", 1, 2),
        ]);
        var (status, code) = await admin.PostError("/api/catalog/loads", bad);
        Assert.True(status == 422 && code == "carga.invalida", $"{status} {code}");

        var empty = await admin.PostError("/api/catalog/loads", new LoadPlan("x", null, null, null, null, null, null, []));
        Assert.Equal("carga.vacia", empty.Code);

        var made = await admin.PostOk<LoadBatchDto>("/api/catalog/loads",
            new LoadPlan("uno.csv", null, null, null, null, null, null, [New($"Base {t}", "frenos", null, "Unidad", 1, 2, new LoadPlace("A-06", 1))]));
        var p = Assert.Single((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);
        LoadProduct Twice() => new([2], LoadMode.Actualizar, p.Id, p.Name, null, "frenos", null, "Unidad", 9, 19, null, null, null, null, null, null, null);
        var twice = await admin.PostError("/api/catalog/loads", new LoadPlan("dos.csv", null, null, null, null, null, null, [Twice(), Twice()]));
        Assert.Equal(422, twice.Status);
        Assert.True(made.CanUndo);
    }

    [Fact]
    public async Task Un_archivo_grande_en_partes_se_revisa_antes_y_se_deshace_entero()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Carga Partes");
        var t = Tag();
        var cats = new List<LoadCategory> { new("nuevo:cat", $"Baterías {t}") };
        var shelves = new List<LoadShelf> { new("A-61", $"Baterías {t}") };
        LoadProduct Bat(int i) => New($"Batería {i} {t}", "nuevo:cat", null, "Unidad", 50, 90, new LoadPlace("A-61", 2));
        var all = new LoadPlan("baterias.xlsx", cats, null, null, shelves, null, null, [Bat(1), Bat(2), Bat(3)]);

        // La revisión no crea nada
        var check = await admin.PostOk<LoadCheckDto>("/api/catalog/loads/check", all, idempotent: false);
        Assert.True(check.Ok);
        Assert.Empty((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);
        Assert.DoesNotContain(await admin.GetOk<List<CategoryDto>>("/api/catalog/categories"), c => c.Name == $"Baterías {t}");

        // Con errores, la revisión los dice
        var (status, code) = await admin.PostError("/api/catalog/loads/check", all with { Products = [Bat(1), Bat(2) with { SaleUnit = "Inventada" }] });
        Assert.Equal(422, status);
        Assert.Equal("carga.invalida", code);

        var group = Guid.NewGuid();
        var one = await admin.PostOk<LoadBatchDto>("/api/catalog/loads", all with { Products = [Bat(1), Bat(2)], Group = group, Part = 1, Parts = 2 });
        var two = await admin.PostOk<LoadBatchDto>("/api/catalog/loads", all with { Products = [Bat(3)], Group = group, Part = 2, Parts = 2 });
        Assert.Equal(3, (await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items.Count);
        Assert.Equal(1, two.Summary.CategoriesCreated + one.Summary.CategoriesCreated);

        // La primera parte se puede deshacer aunque la segunda sea más reciente: es la misma carga
        var list = await admin.GetOk<List<LoadBatchDto>>("/api/catalog/loads");
        Assert.True(list.Single(b => b.Id == one.Id).CanUndo, list.Single(b => b.Id == one.Id).UndoBlockedReason);
        await admin.PostOk<LoadBatchDto>($"/api/catalog/loads/{one.Id}/undo", new { }, idempotent: false);
        Assert.Empty((await admin.GetOk<Page<ProductListItem>>($"/api/catalog/products?q={t}&all=true")).Items);
        list = await admin.GetOk<List<LoadBatchDto>>("/api/catalog/loads");
        Assert.All(list.Where(b => b.Group == group), b => Assert.Equal(ImportStatus.Deshecha, b.Status));
        Assert.DoesNotContain(await admin.GetOk<List<CategoryDto>>("/api/catalog/categories"), c => c.Name == $"Baterías {t}");
    }

    [Fact]
    public async Task La_secretaria_no_puede_cargar()
    {
        Assert.SkipUnless(ApiFixture.Configured, "Falta AUTOSTOCK_TEST_DB");
        var sec = await api.ClientAsAsync(Role.Secretaria, "Secretaria Carga");
        var (status, _) = await sec.PostError("/api/catalog/loads",
            new LoadPlan("x.csv", null, null, null, null, null, null, [New("X", "frenos", null, "Unidad", 1, 2)]));
        Assert.Equal(403, status);
    }
}
