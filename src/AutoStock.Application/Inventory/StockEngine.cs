using AutoStock.Application.Abstractions;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Common;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AutoStock.Application.Inventory;

/// <summary>De qué grupo y ubicación sale (o se mueve) una cantidad, y qué unidades son.</summary>
public sealed record Pick(Guid LotId, string Lot, string Code, decimal Qty, List<string> Units);

/// <summary>Lo que el usuario eligió a mano (fuera del orden de llegada).</summary>
public sealed record PickInput(Guid LotId, string Code, decimal Qty, List<string>? Units);

/// <summary>Existencias de una pieza cargadas y bloqueadas para operar.</summary>
public sealed class StockState
{
    public required Product Product { get; init; }
    public required List<Lot> Lots { get; init; }
    public required List<StockUnit> Units { get; init; }
    public required List<Reservation> Reservations { get; init; }

    public decimal OnHand(ZoneCode z) => Lots.SelectMany(l => l.Places).Where(p => p.Zone == z).Sum(p => p.Qty);
    public decimal Physical => Lots.SelectMany(l => l.Places).Sum(p => p.Qty);
    public decimal Reserved(ReservationKind k) => Reservations.Where(r => r.IsActive && r.Kind == k).Sum(r => r.Qty);

    /// <summary>
    /// Disponible para mostrador: zona A menos lo reservado. Lo que reserva el Taller sale primero de B;
    /// si B no alcanza, toma de A. B es del Taller y C (Cuarentena) nunca cuenta.
    /// </summary>
    public decimal AvailableCounter =>
        Math.Max(0, OnHand(ZoneCode.A) - Reserved(ReservationKind.Venta) - Math.Max(0, Reserved(ReservationKind.Taller) - OnHand(ZoneCode.B)));

    /// <summary>Disponible para el Taller: A + B menos todo lo reservado.</summary>
    public decimal AvailableWorkshop =>
        Math.Max(0, OnHand(ZoneCode.A) + OnHand(ZoneCode.B) - Reserved(ReservationKind.Venta) - Reserved(ReservationKind.Taller));
}

/// <summary>
/// Motor de existencias. Toda entrada, salida, traslado y reserva pasa por aquí, dentro de una
/// transacción y con la fila de la pieza bloqueada (SELECT … FOR UPDATE): dos personas entregando
/// la última unidad no pueden descontarla dos veces. Cada cambio deja su movimiento en el libro.
/// </summary>
public sealed class StockEngine(IAppDbContext db, ISequenceService seq, IClock clock)
{
    /// <summary>
    /// A dónde va la mercancía. La ubicación pedida si es válida, de ese tipo (o de cualquiera con anyKind) y
    /// su bodega existe; si no, la de la ficha; si no, la primera estantería de la primera bodega de ese tipo.
    /// Sin ninguna bodega de ese tipo avisa: las bodegas se pueden quitar todas.
    /// </summary>
    public async Task<string> PlaceAsync(string? wanted, string? productLocation, ZoneCode kind, CancellationToken ct, bool anyKind = false)
    {
        var bodegas = await db.Zones.AsNoTracking().Select(z => new { z.Code, z.Kind }).ToListAsync(ct);
        bool Ok(string? code, bool any) =>
            code is { } c && Locations.IsValid(c) && (any || Locations.ZoneOf(c) == kind) && bodegas.Any(b => b.Code == Locations.BodegaOf(c));
        var w = wanted?.Trim().ToUpperInvariant();
        if (Ok(w, anyKind)) return w!;
        Rule.Ensure(string.IsNullOrWhiteSpace(w) || !Locations.IsValid(w) || bodegas.Any(b => b.Code == Locations.BodegaOf(w)),
            "bodega.no_existe", $"La bodega de {w} ya no existe: elige otra ubicación.");
        var loc = productLocation?.Trim().ToUpperInvariant();
        if (Ok(loc, false)) return loc!;
        var first = bodegas.Where(b => b.Kind == kind).Select(b => b.Code).OrderBy(c => c.Length).ThenBy(c => c).FirstOrDefault();
        Rule.Ensure(first is not null, "bodega.falta", kind switch
        {
            ZoneCode.C => "No hay una bodega de Cuarentena para las devoluciones y las piezas dañadas. Créala en Configuración → Bodegas y estanterías.",
            ZoneCode.B => "No hay una bodega del Taller. Créala en Configuración → Bodegas y estanterías.",
            _ => "No hay ninguna bodega de venta. Créala en Configuración → Bodegas y estanterías.",
        });
        var shelf = await db.Shelves.AsNoTracking().Where(s => s.Code.StartsWith(first + "-")).OrderBy(s => s.Code).Select(s => s.Code).FirstOrDefaultAsync(ct);
        return shelf ?? $"{first}-01";
    }

    /// <summary>Bloquea las piezas en orden de id (evita interbloqueos). Requiere transacción abierta.</summary>
    public async Task LockAsync(IEnumerable<Guid> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().Order().ToArray();
        if (ids.Length == 0) return;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM catalog.products WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", ct);
    }

    public async Task<StockState> LoadAsync(Guid productId, CancellationToken ct, bool lockRow = true)
    {
        if (lockRow) await LockAsync([productId], ct);
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw Rule.NotFound("pieza", "No existe esa pieza.");
        var lots = await db.Lots.Include(l => l.Places)
            .Where(l => l.ProductId == productId && l.Places.Any(p => p.Qty > 0))
            .OrderBy(l => l.ReceivedAt).ThenBy(l => l.Number)
            .ToListAsync(ct);
        var units = await db.Units.Where(u => u.ProductId == productId && u.Status == UnitStatus.EnBodega).OrderBy(u => u.N).ToListAsync(ct);
        var reservations = await db.Reservations.Where(r => r.ProductId == productId && r.ReleasedAt == null).ToListAsync(ct);
        return new StockState { Product = product, Lots = lots, Units = units, Reservations = reservations };
    }

    // ---- Entradas ---------------------------------------------------------------------------

    /// <summary>Entra mercancía: forma un grupo nuevo (o completa uno) y crea el código de cada unidad.</summary>
    public async Task<Lot> ReceiveAsync(StockState s, decimal qty, string code, LotOrigin origin, decimal unitCost, Actor by, string? reference,
        string? note, CancellationToken ct, Lot? into = null, Guid? purchaseOrderId = null, Guid? supplierId = null,
        MovementType movement = MovementType.Entrada, bool flag = false, string? lotNumber = null)
    {
        s.Product.EnsureQty(qty);
        EnsureLocation(code);
        var now = clock.Now;
        var lot = into;
        if (lot is null)
        {
            lot = new Lot(lotNumber ?? await seq.NextAsync(Domain.Settings.Sequences.Lote, ct), s.Product.Id, origin, unitCost, by, now, purchaseOrderId, supplierId, reference);
            db.Lots.Add(lot);
            s.Lots.Add(lot);
        }
        lot.Add(code, qty, countsAsIn: true);
        var unitCodes = CreateUnits(s, lot, qty, code, by, reference, "Entrada");
        AddMovement(movement, s.Product.Id, qty, null, Locations.ZoneOf(code), reference, note ?? $"Grupo {lot.Number}", by, now,
            toCode: code, lotId: lot.Id, units: unitCodes, flag: flag);
        // Una pieza recién creada toma su primera ubicación
        if (s.Product.Location is null || !Locations.IsValid(s.Product.Location)) s.Product.Location = code.StartsWith('C') ? s.Product.Location : code;
        return lot;
    }

    /// <summary>
    /// Vuelve a entrar algo que había salido (devolución del cliente o del Taller). Si se conocen las
    /// unidades, vuelven ellas mismas a su grupo; si no, al grupo indicado o a uno nuevo.
    /// </summary>
    public async Task<List<string>> PutBackAsync(StockState s, decimal qty, string code, LotOrigin origin, Actor by, string reference, string? note,
        MovementType movement, CancellationToken ct, IReadOnlyCollection<string>? unitCodes = null, Guid? lotHint = null)
    {
        s.Product.EnsureQty(qty);
        EnsureLocation(code);
        var now = clock.Now;
        var back = new List<string>();
        Guid? lotId = null;

        if (unitCodes is { Count: > 0 })
        {
            var codes = unitCodes.ToArray();
            var units = await db.Units.Where(u => u.ProductId == s.Product.Id && codes.Contains(u.Code) && u.Status != UnitStatus.EnBodega).ToListAsync(ct);
            foreach (var u in units)
            {
                var lot = s.Lots.FirstOrDefault(l => l.Id == u.LotId) ?? await db.Lots.Include(l => l.Places).FirstAsync(l => l.Id == u.LotId, ct);
                if (!s.Lots.Contains(lot)) s.Lots.Add(lot);
                lot.Add(code, 1, countsAsIn: false);
                u.BackIn(code);
                s.Units.Add(u);
                db.UnitEvents.Add(new UnitEvent(u.Id, "Regresa a bodega", by, now, reference, to: code, note: note));
                back.Add(u.Code);
                lotId = lot.Id;
            }
        }

        var rest = qty - back.Count;
        if (rest > 0)
        {
            var lot = lotHint is { } h
                ? s.Lots.FirstOrDefault(l => l.Id == h) ?? await db.Lots.Include(l => l.Places).FirstOrDefaultAsync(l => l.Id == h, ct)
                : null;
            if (lot is null)
            {
                lot = new Lot(await seq.NextAsync(Domain.Settings.Sequences.Lote, ct), s.Product.Id, origin, s.Product.Cost, by, now, sourceRef: reference);
                db.Lots.Add(lot);
                lot.Add(code, rest, countsAsIn: true);
            }
            else lot.Add(code, rest, countsAsIn: false);
            if (!s.Lots.Contains(lot)) s.Lots.Add(lot);
            back.AddRange(CreateUnits(s, lot, rest, code, by, reference, "Regresa a bodega"));
            lotId ??= lot.Id;
        }

        AddMovement(movement, s.Product.Id, qty, null, Locations.ZoneOf(code), reference, note, by, now, toCode: code, lotId: lotId, units: back);
        return back;
    }

    // ---- Salidas y traslados --------------------------------------------------------------

    /// <summary>Sugiere de dónde sacar: por zona en el orden dado y, dentro de ella, lo que llegó primero.</summary>
    public List<Pick> Suggest(StockState s, decimal qty, params ZoneCode[] zones)
    {
        var picks = new List<Pick>();
        var need = qty;
        foreach (var zone in zones)
            foreach (var lot in s.Lots)
                foreach (var place in lot.Places.Where(p => p.Zone == zone && p.Qty > 0).OrderBy(p => p.Code))
                {
                    if (need <= 0) return picks;
                    var take = Math.Min(need, place.Qty);
                    picks.Add(new Pick(lot.Id, lot.Number, place.Code, take, UnitsAt(s, lot.Id, place.Code, take)));
                    need -= take;
                }
        return picks;
    }

    /// <summary>Valida lo elegido a mano: grupos y ubicaciones reales, zonas permitidas y la cantidad justa.</summary>
    public List<Pick> Resolve(StockState s, decimal qty, IReadOnlyList<PickInput>? chosen, params ZoneCode[] zones)
    {
        List<Pick> picks;
        if (chosen is null || chosen.Count == 0) picks = Suggest(s, qty, zones);
        else
        {
            picks = [];
            foreach (var c in chosen)
            {
                var lot = s.Lots.FirstOrDefault(l => l.Id == c.LotId)
                    ?? throw Rule.Invalid("stock.grupo", "Ese grupo no tiene existencias de esta pieza.");
                Rule.Ensure(zones.Contains(Locations.ZoneOf(c.Code)), "stock.zona", $"No se puede sacar de {c.Code} para esta operación.");
                Rule.Ensure(lot.QtyAt(c.Code) >= c.Qty, "stock.insuficiente", $"El grupo {lot.Number} solo tiene {lot.QtyAt(c.Code):0.###} en {c.Code}.");
                var units = c.Units is { Count: > 0 } u
                    ? s.Units.Where(x => x.LotId == lot.Id && x.Location == c.Code && u.Contains(x.Code)).Select(x => x.Code).ToList()
                    : UnitsAt(s, lot.Id, c.Code, c.Qty);
                Rule.Ensure(c.Units is not { Count: > 0 } || units.Count == c.Units.Count, "stock.unidad", "Alguna de las unidades elegidas no está en esa ubicación.");
                picks.Add(new Pick(lot.Id, lot.Number, c.Code, c.Qty, units));
            }
        }
        var total = picks.Sum(p => p.Qty);
        Rule.Ensure(total >= qty, "stock.insuficiente",
            $"No alcanza: {s.Product.Key} tiene {total:0.###} en {string.Join("/", zones)} y se necesitan {qty:0.###}.");
        Rule.Ensure(total == qty, "stock.seleccion", "La cantidad elegida no coincide con la pedida.");
        return picks;
    }

    /// <summary>Sale del inventario (venta, Taller, cambio, baja, envío al proveedor).</summary>
    public void TakeOut(StockState s, IReadOnlyList<Pick> picks, MovementType movement, UnitStatus outStatus, Actor by, string reference, string? note,
        bool negative = false, bool flag = false)
    {
        var now = clock.Now;
        foreach (var p in picks)
        {
            var lot = s.Lots.First(l => l.Id == p.LotId);
            lot.Take(p.Code, p.Qty);
            foreach (var u in s.Units.Where(u => p.Units.Contains(u.Code)).ToList())
            {
                u.Out(outStatus, reference);
                s.Units.Remove(u);
                db.UnitEvents.Add(new UnitEvent(u.Id, MovementLabel(movement), by, now, reference, from: p.Code, note: note));
            }
        }
        var first = picks.FirstOrDefault();
        // En el libro, un ajuste a la baja lleva la cantidad en negativo
        var qty = picks.Sum(p => p.Qty);
        AddMovement(movement, s.Product.Id, negative ? -qty : qty, first is null ? null : Locations.ZoneOf(first.Code), null, reference,
            note ?? PicksNote(picks), by, now, fromCode: first?.Code, lotId: first?.LotId, units: [.. picks.SelectMany(p => p.Units)], flag: flag);
    }

    /// <summary>Mueve entre ubicaciones (traslado, a Cuarentena, reubicación). No cambia el total.</summary>
    public void Move(StockState s, IReadOnlyList<Pick> picks, string toCode, Actor by, string? reference, string? note, MovementType? type = null)
    {
        EnsureLocation(toCode);
        var now = clock.Now;
        var toZone = Locations.ZoneOf(toCode);
        foreach (var p in picks)
        {
            var lot = s.Lots.First(l => l.Id == p.LotId);
            lot.Take(p.Code, p.Qty);
            lot.Add(toCode, p.Qty, countsAsIn: false);
            foreach (var u in s.Units.Where(u => p.Units.Contains(u.Code)))
            {
                u.MoveTo(toCode);
                db.UnitEvents.Add(new UnitEvent(u.Id, toZone == ZoneCode.C ? "A cuarentena" : "Traslado", by, now, reference, p.Code, toCode, note));
            }
        }
        var first = picks.First();
        var mv = type ?? (toZone == ZoneCode.C ? MovementType.ACuarentena : MovementType.Traslado);
        AddMovement(mv, s.Product.Id, picks.Sum(p => p.Qty), Locations.ZoneOf(first.Code), toZone, reference, note, by, now,
            fromCode: first.Code, toCode: toCode, lotId: first.LotId, units: [.. picks.SelectMany(p => p.Units)]);
    }

    // ---- Reservas ---------------------------------------------------------------------------

    public void Reserve(StockState s, decimal qty, ReservationKind kind, Guid sourceId, string sourceRef, Actor by, DateTimeOffset? expires)
    {
        var have = kind == ReservationKind.Venta ? s.AvailableCounter : s.AvailableWorkshop;
        Rule.Ensure(have >= qty, "stock.insuficiente", $"{s.Product.Key} tiene {have:0.###} disponible y se necesitan {qty:0.###}.");
        var r = new Reservation(s.Product.Id, qty, kind, sourceId, sourceRef, clock.Now, expires);
        db.Reservations.Add(r);
        s.Reservations.Add(r);
        AddMovement(MovementType.Reserva, s.Product.Id, qty, kind == ReservationKind.Venta ? ZoneCode.A : ZoneCode.B, null, sourceRef, null, by, clock.Now);
    }

    /// <summary>Libera las reservas de un documento. Con motivo deja el movimiento "Libera reserva".</summary>
    public void Release(StockState s, Guid sourceId, string? reason, Actor by)
    {
        foreach (var r in s.Reservations.Where(r => r.IsActive && r.SourceId == sourceId))
        {
            r.Release(clock.Now, reason);
            if (reason is not null)
                AddMovement(MovementType.LiberaReserva, s.Product.Id, r.Qty, r.Kind == ReservationKind.Venta ? ZoneCode.A : ZoneCode.B, null, r.SourceRef, reason, by, clock.Now);
        }
    }

    // ---- Apoyo ------------------------------------------------------------------------------

    public StockMovement AddMovement(MovementType type, Guid productId, decimal qty, ZoneCode? from, ZoneCode? to, string? reference, string? note, Actor by,
        DateTimeOffset at, string? fromCode = null, string? toCode = null, Guid? lotId = null, List<string>? units = null, bool flag = false)
    {
        var m = new StockMovement(type, productId, qty, from, to, reference, note, by, at)
        {
            FromCode = fromCode, ToCode = toCode, LotId = lotId, UnitCodes = units ?? [], Flag = flag,
        };
        db.Movements.Add(m);
        return m;
    }

    public static string PicksNote(IEnumerable<Pick> picks) => string.Join(" · ", picks.Select(k =>
        k.Units.Count > 0 ? $"Unidad{(k.Units.Count > 1 ? "es" : "")} {string.Join(", ", k.Units)} en {k.Code}" : $"Grupo {k.Lot} en {k.Code} ({k.Qty:0.###})"));

    private List<string> UnitsAt(StockState s, Guid lotId, string code, decimal qty) =>
        s.Units.Where(u => u.LotId == lotId && u.Location == code).OrderBy(u => u.N).Take((int)Math.Floor(qty)).Select(u => u.Code).ToList();

    private List<string> CreateUnits(StockState s, Lot lot, decimal qty, string code, Actor by, string? reference, string eventType)
    {
        if (!s.Product.TrackUnits) return [];
        var codes = new List<string>();
        for (var i = 0; i < (int)qty; i++)
        {
            var u = new StockUnit(lot, lot.NextUnitNumber(), code);
            db.Units.Add(u);
            s.Units.Add(u);
            db.UnitEvents.Add(new UnitEvent(u.Id, eventType, by, clock.Now, reference, to: code));
            codes.Add(u.Code);
        }
        return codes;
    }

    private static void EnsureLocation(string code) =>
        Rule.Ensure(Locations.IsValid(code), "ubicacion.invalida", $"La ubicación {code} no es válida (ejemplo: A-01-2).");

    public static string MovementLabel(MovementType t) => t switch
    {
        MovementType.Entrada => "Entrada",
        MovementType.Salida => "Salida",
        MovementType.Reserva => "Reserva",
        MovementType.LiberaReserva => "Libera reserva",
        MovementType.Traslado => "Traslado",
        MovementType.ACuarentena => "A cuarentena",
        MovementType.Ajuste => "Ajuste",
        MovementType.EntregaTaller => "Entrega a Taller",
        MovementType.Devolucion => "Devolución",
        MovementType.CambioAlCliente => "Cambio al cliente",
        MovementType.RegresaAlCliente => "Regresa al cliente",
        MovementType.EnvioProveedor => "Envío a proveedor",
        MovementType.Reubicacion => "Reubicación",
        _ => t.ToString(),
    };
}
