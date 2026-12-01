using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Clients;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Seq = AutoStock.Domain.Settings.Sequences;

namespace AutoStock.Application.Clients;

public sealed record AddressDto(string? Province, string? District, string? Corregimiento, string? Line);
public sealed record ClientInput(ClientKind Kind, string Name, string? TradeName, string? DocType, string? Doc, string? Dv, string? Receiver, List<string>? Phones, string? Email,
    AddressDto? Address, string? ContactName, string? ContactPhone, string? Channel, bool OptIn, string? Notes, List<string>? Vehicles);
public sealed record ClientDto(Guid Id, string Code, ClientKind Kind, string Name, string? TradeName, string? DocType, string? Doc, string? Dv, string? Receiver, List<string> Phones,
    string? Email, AddressDto Address, string? ContactName, string? ContactPhone, string? Channel, bool OptIn, string? Notes, List<string> Vehicles, ClientOrigin Origin,
    string? AutoclientId, bool IsGeneric, DateTimeOffset Since);
public sealed record ClientBalance(int Purchases, decimal Spent, decimal Cost, decimal Margin, DateTimeOffset? LastPurchase);
public sealed record VehicleInput(string Vehicle);

/// <summary>Clientes del autorepuesto. Los del Taller se copian de AutoClient; desde ahí la copia es nuestra.</summary>
public sealed class ClientService(IAppDbContext db, IUnitOfWork uow, ISequenceService seq, IAutoClientGateway autoclient, ICurrentUser me, IClock clock)
{
    public async Task<Page<ClientDto>> SearchAsync(string? q, int skip, int take, CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        var query = db.Clients.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower();
            query = query.Where(c => c.Name.ToLower().Contains(t) || (c.Doc != null && c.Doc.Contains(t)) || c.Phones.Any(p => p.Contains(t)) || c.Code.ToLower() == t);
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(c => c.Name).Skip(skip).Take(Math.Clamp(take, 1, 100)).ToListAsync(ct);
        return new Page<ClientDto>([.. rows.Select(ToDto)], total, skip, take);
    }

    public async Task<ClientDto> GetAsync(Guid id, CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        return ToDto(await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw Rule.NotFound("cliente", "No existe ese cliente."));
    }

    public Task<ClientDto> CreateAsync(ClientInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        Validate(input);
        await EnsureUniqueDocAsync(input.Doc, null, ct);
        var c = new Client(await seq.NextAsync(Seq.Cliente, ct), input.Name, input.Kind, clock.Now);
        Apply(c, input);
        db.Clients.Add(c);
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }, ct);

    /// <summary>Los datos del cliente son nuestros: se editan aquí aunque venga del Taller.</summary>
    public Task<ClientDto> UpdateAsync(Guid id, ClientInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        Validate(input);
        var c = await db.Clients.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("cliente", "No existe ese cliente.");
        await EnsureUniqueDocAsync(input.Doc, id, ct);
        c.Kind = input.Kind;
        c.Name = input.Name.Trim();
        Apply(c, input);
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }, ct);

    public Task<ClientDto> AddVehicleAsync(Guid id, VehicleInput input, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var c = await db.Clients.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw Rule.NotFound("cliente", "No existe ese cliente.");
        c.AddVehicle(input.Vehicle);
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }, ct);

    /// <summary>Busca en AutoClient los clientes del Taller que todavía no están aquí.</summary>
    public async Task<IReadOnlyList<AutoClientCustomer>> SearchTallerAsync(string q, CancellationToken ct)
    {
        Guard.Require(me, Permission.Vender);
        if (!autoclient.IsConfigured) return [];
        var found = await autoclient.SearchCustomersAsync(q, ct);
        var ids = found.Select(f => f.Id).ToList();
        var have = await db.Clients.Where(c => c.AutoclientId != null && ids.Contains(c.AutoclientId)).Select(c => c.AutoclientId!).ToListAsync(ct);
        return [.. found.Where(f => !have.Contains(f.Id))];
    }

    /// <summary>Copia un cliente de AutoClient: nombre, teléfono, correo, dirección y vehículos. Su id evita duplicarlo.</summary>
    public Task<ClientDto> ImportFromTallerAsync(string autoclientId, CancellationToken ct) => uow.InTransactionAsync(async () =>
    {
        Guard.Require(me, Permission.Vender);
        var existing = await db.Clients.FirstOrDefaultAsync(c => c.AutoclientId == autoclientId, ct);
        if (existing is not null) return ToDto(existing);
        Rule.Ensure(autoclient.IsConfigured, "autoclient.no_configurado", "La conexión con AutoClient no está configurada.");
        var ac = await autoclient.GetCustomerAsync(autoclientId, ct) ?? throw Rule.NotFound("cliente_taller", "Ese cliente no existe en AutoClient.");
        var c = Client.FromTaller(await seq.NextAsync(Seq.Cliente, ct), ac.Id, ac.Name, ac.Phone, ac.Email, ac.Address, ac.Vehicles, clock.Now);
        db.Clients.Add(c);
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }, ct);

    /// <summary>Rentabilidad del cliente (solo Administración).</summary>
    public async Task<ClientBalance> BalanceAsync(Guid id, CancellationToken ct)
    {
        Guard.Require(me, Permission.VerCostos);
        var sales = await db.Sales.AsNoTracking().Include(s => s.Lines).Where(s => s.ClientId == id && s.Status == SaleStatus.Facturada).ToListAsync(ct);
        var cost = Money.R2(sales.Sum(s => s.Lines.Sum(l => l.Cost * l.Qty)));
        var spent = Money.R2(sales.Sum(s => s.Subtotal));
        return new ClientBalance(sales.Count, spent, cost, Money.R2(spent - cost), sales.MaxBy(s => s.Delivered?.At)?.Delivered?.At);
    }

    private static void Validate(ClientInput i)
    {
        Rule.Ensure(!string.IsNullOrWhiteSpace(i.Name), "cliente.nombre", "El cliente necesita nombre.");
        Rule.Ensure((i.Phones?.Count ?? 0) <= 3, "cliente.telefonos", "Hasta 3 teléfonos.");
    }

    private async Task EnsureUniqueDocAsync(string? doc, Guid? self, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(doc)) return;
        var d = doc.Trim();
        Rule.Ensure(!await db.Clients.AnyAsync(c => c.Doc == d && c.Id != self, ct), "cliente.duplicado", $"Ya hay un cliente con el documento {d}.");
    }

    private static void Apply(Client c, ClientInput i)
    {
        c.TradeName = i.TradeName; c.DocType = i.DocType; c.Doc = i.Doc?.Trim(); c.Dv = i.Dv; c.Receiver = i.Receiver;
        c.Phones = i.Phones?.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList() ?? [];
        c.Email = i.Email?.Trim(); c.ContactName = i.ContactName; c.ContactPhone = i.ContactPhone; c.Channel = i.Channel; c.OptIn = i.OptIn; c.Notes = i.Notes;
        c.Address = new Address { Province = i.Address?.Province, District = i.Address?.District, Corregimiento = i.Address?.Corregimiento, Line = i.Address?.Line };
        if (i.Vehicles is not null) c.Vehicles = i.Vehicles.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
    }

    public static ClientDto ToDto(Client c) => new(c.Id, c.Code, c.Kind, c.Name, c.TradeName, c.DocType, c.Doc, c.Dv, c.Receiver, c.Phones, c.Email,
        new AddressDto(c.Address.Province, c.Address.District, c.Address.Corregimiento, c.Address.Line), c.ContactName, c.ContactPhone, c.Channel, c.OptIn, c.Notes,
        c.Vehicles, c.Origin, c.AutoclientId, c.IsGeneric, c.Since);
}
