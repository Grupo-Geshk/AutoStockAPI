using System.Diagnostics;
using AutoStock.Application.Catalog;
using AutoStock.Domain.Identity;

namespace AutoStock.Integration.Tests;

/// <summary>Tiempo de una carga grande (solo con AUTOSTOCK_PERF=N, el número de repuestos).</summary>
[Collection("api")]
public sealed class LoadPerfTests(ApiFixture api, ITestOutputHelper output)
{
    [Fact]
    public async Task Carga_grande_dentro_del_tiempo()
    {
        var n = int.TryParse(Environment.GetEnvironmentVariable("AUTOSTOCK_PERF"), out var v) ? v : 0;
        Assert.SkipUnless(ApiFixture.Configured && n > 0, "Solo con AUTOSTOCK_PERF");
        var admin = await api.ClientAsAsync(Role.Admin, "Admin Perf");
        var t = Guid.NewGuid().ToString("N")[..6];
        var products = Enumerable.Range(1, n).Select(i => new LoadProduct([i + 1], LoadMode.Crear, null, $"Repuesto {i} {t}", i % 3 == 0 ? "Bosch" : "NGK",
            "frenos", null, i % 10 == 0 ? "Litro" : "Unidad", 5 + i % 7, 9 + i % 11, 1, null, null, [$"P{i}-{t}"], [], null,
            [new LoadPlace($"A-{1 + i % 20:00}-{1 + i % 4}", 1 + i % 9), .. (i % 5 == 0 ? new[] { new LoadPlace("B-01", 2) } : [])])).ToList();
        var plan = new LoadPlan($"perf-{t}.xlsx", null, null, null, null, null, null, products);
        var sw = Stopwatch.StartNew();
        await admin.PostOk<LoadCheckDto>("/api/catalog/loads/check", plan, idempotent: false);
        Console.WriteLine($"PERF revisar {n}: {sw.Elapsed.TotalSeconds:0.0} s");
        sw.Restart();
        var r = await admin.PostOk<LoadBatchDto>("/api/catalog/loads", plan);
        output.WriteLine($"{n} repuestos, {r.Summary.Units} unidades: {sw.Elapsed.TotalSeconds:0.0} s");
        Console.WriteLine($"PERF {n} repuestos, {r.Summary.Units} unidades: {sw.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(n, r.Summary.ProductsCreated);
        sw.Restart();
        await admin.PostOk<LoadBatchDto>($"/api/catalog/loads/{r.Id}/undo", new { }, idempotent: false);
        Console.WriteLine($"PERF deshacer: {sw.Elapsed.TotalSeconds:0.0} s");
    }
}
