using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Settings;
using AutoStock.Domain.Workshop;

namespace AutoStock.Domain.Tests;

public class TotalsTests
{
    [Fact]
    public void Descuento_sobre_bruto_e_itbms_sobre_subtotal()
    {
        var t = Totals.From([(2m, 10m), (1m, 5.5m)], DiscountMode.Pct, 10, 0.07m);
        Assert.Equal(25.50m, t.Gross);
        Assert.Equal(2.55m, t.Discount);
        Assert.Equal(22.95m, t.Subtotal);
        Assert.Equal(1.61m, t.Tax);
        Assert.Equal(24.56m, t.Total);
    }

    [Fact]
    public void Descuento_en_monto_nunca_pasa_del_bruto()
    {
        var t = Totals.From([(1m, 8m)], DiscountMode.Amount, 20, 0.07m);
        Assert.Equal(8m, t.Discount);
        Assert.Equal(0m, t.Total);
    }

    [Fact]
    public void Cantidades_decimales_redondean_a_centavos()
    {
        var t = Totals.From([(2.5m, 4.99m)], null, 0, 0.07m);
        Assert.Equal(12.48m, t.Gross);
    }
}

public class PriceCheckTests
{
    [Theory]
    [InlineData(10.0, 6, 10.0, "Normal")]
    [InlineData(9.0, 6, 10.0, "Ajuste")]      // 10 % y B/.1: dentro del límite
    [InlineData(8.0, 6, 10.0, "Limite")]      // 20 %: fuera
    [InlineData(94.0, 60, 100.0, "Limite")]   // 6 %, pero B/.6 por unidad: fuera
    [InlineData(5.0, 6, 10.0, "BajoCosto")]
    public void Clasifica_el_precio(double price, double cost, double list, string expected)
    {
        var kind = PriceCheck.Of((decimal)price, (decimal)cost, (decimal)list, 0.15m, 5m);
        Assert.Equal(expected, kind.ToString());
    }

    [Fact]
    public void Solo_limite_y_bajo_costo_piden_aprobacion()
    {
        Assert.False(PriceCheck.NeedsApproval(PriceKind.Ajuste));
        Assert.True(PriceCheck.NeedsApproval(PriceKind.Limite));
        Assert.True(PriceCheck.NeedsApproval(PriceKind.BajoCosto));
    }
}

public class LotTests
{
    private static Lot NewLot() => new("L-0001", Guid.NewGuid(), LotOrigin.Compra, 3.25m, Actor.System, DateTimeOffset.UtcNow);

    [Fact]
    public void Entra_y_sale_por_ubicacion_con_decimales()
    {
        var lot = NewLot();
        lot.Add("A-01-2", 4.5m, countsAsIn: true);
        lot.Take("A-01-2", 1.25m);
        Assert.Equal(3.25m, lot.QtyAt("A-01-2"));
        Assert.Equal(4.5m, lot.QtyIn);
    }

    [Fact]
    public void No_saca_mas_de_lo_que_hay()
    {
        var lot = NewLot();
        lot.Add("A-01", 2, countsAsIn: true);
        var ex = Assert.Throws<BusinessRuleException>(() => lot.Take("A-01", 3));
        Assert.Equal("stock.insuficiente", ex.Code);
    }

    [Fact]
    public void No_saca_de_una_ubicacion_vacia()
    {
        var ex = Assert.Throws<BusinessRuleException>(() => NewLot().Take("B-01", 1));
        Assert.Equal("stock.ubicacion", ex.Code);
    }
}

public class LocationTests
{
    [Theory]
    [InlineData("A-01", true)]
    [InlineData("B-12-3", true)]
    [InlineData("C-05-10", true)]
    [InlineData("D-01", false)]
    [InlineData("A-1", false)]
    [InlineData("a-01", false)]
    public void Valida_el_formato(string code, bool ok) => Assert.Equal(ok, Locations.IsValid(code));

    [Fact]
    public void La_zona_sale_de_la_letra() => Assert.Equal(ZoneCode.C, Locations.ZoneOf("C-02-1"));
}

public class WorkshopTests
{
    private static readonly Actor Mechanic = new(Guid.NewGuid(), "Mecánico");

    [Fact]
    public void Debajo_del_umbral_no_pide_aprobacion()
    {
        var r = new PartRequest("ST-0001", "ot-55", null, Mechanic, Guid.NewGuid(), 2, 20, 30, false, 100, DateTimeOffset.UtcNow);
        Assert.Equal(PartRequestStatus.Solicitada, r.Status);
        Assert.Equal("OT-55", r.WorkOrder);
    }

    [Fact]
    public void El_acumulado_de_la_orden_llega_al_umbral()
    {
        var r = new PartRequest("ST-0002", "OT-55", null, Mechanic, Guid.NewGuid(), 1, 40, 60, false, 100, DateTimeOffset.UtcNow);
        Assert.Equal(PartRequestStatus.PendienteAprobacion, r.Status);
    }

    [Fact]
    public void Pieza_especial_siempre_pide_aprobacion()
    {
        var r = new PartRequest("ST-0003", "OT-56", null, Mechanic, Guid.NewGuid(), 1, 1, 0, true, 100, DateTimeOffset.UtcNow);
        Assert.Equal(PartRequestStatus.PendienteAprobacion, r.Status);
    }
}

public class IdentityTests
{
    [Fact]
    public void Cinco_intentos_bloquean_quince_minutos()
    {
        var now = DateTimeOffset.UtcNow;
        var u = new User("Ana", "ana@x.com", Role.Secretaria, null, null, now);
        for (var i = 0; i < 5; i++) u.LoginFailed(now);
        Assert.True(u.IsLocked(now.AddMinutes(14)));
        Assert.False(u.IsLocked(now.AddMinutes(16)));
    }

    [Fact]
    public void Cambiar_el_rol_invalida_las_sesiones()
    {
        var u = new User("Ana", "ana@x.com", Role.Secretaria, null, null, DateTimeOffset.UtcNow);
        var stamp = u.SecurityStamp;
        u.ChangeRole(Role.Admin);
        Assert.NotEqual(stamp, u.SecurityStamp);
        Assert.True(u.RequiresMfa);
    }

    [Fact]
    public void Permisos_por_rol()
    {
        Assert.True(RolePermissions.Has(Role.Admin, Permission.VerCostos));
        Assert.False(RolePermissions.Has(Role.Secretaria, Permission.VerCostos));
        Assert.True(RolePermissions.Has(Role.Secretaria, Permission.Caja));
        Assert.False(RolePermissions.Has(Role.Mecanico, Permission.Vender));
        Assert.True(RolePermissions.Has(Role.Mecanico, Permission.PedirPieza));
    }
}

public class NumberingTests
{
    [Fact]
    public void Formato_de_numeros_visibles()
    {
        Assert.Equal("V-10484", DocNumber.Format("V", 10484, 5));
        Assert.Equal("FAC-000003", DocNumber.Format("FAC", 3, 6));
    }
}
