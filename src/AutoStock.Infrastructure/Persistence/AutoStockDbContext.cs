using System.Text.Json;
using AutoStock.Application.Abstractions;
using AutoStock.Domain.Approvals;
using AutoStock.Domain.Audit;
using AutoStock.Domain.Cash;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Clients;
using AutoStock.Domain.Common;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Purchasing;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Settings;
using AutoStock.Domain.Workshop;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AutoStock.Infrastructure.Persistence;

/// <summary>
/// Base de datos de Auto Stock (PostgreSQL). Un esquema por módulo, nombres en snake_case,
/// estados como texto con CHECK, dinero en numeric(12,2) y cantidades en numeric(12,3).
/// </summary>
public sealed class AutoStockDbContext(DbContextOptions<AutoStockDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<SupportAccount> SupportAccounts => Set<SupportAccount>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<LoginOtp> LoginOtps => Set<LoginOtp>();
    public DbSet<TrustedDevice> TrustedDevices => Set<TrustedDevice>();
    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();

    public DbSet<BusinessSettings> Business => Set<BusinessSettings>();
    public DbSet<BillingSettings> Billing => Set<BillingSettings>();
    public DbSet<BusinessRules> Rules => Set<BusinessRules>();
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<Shelf> Shelves => Set<Shelf>();
    public DbSet<Sequence> Sequences => Set<Sequence>();

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Subcategory> Subcategories => Set<Subcategory>();
    public DbSet<SaleUnit> SaleUnits => Set<SaleUnit>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductCode> ProductCodes => Set<ProductCode>();
    public DbSet<ProductSupplier> ProductSuppliers => Set<ProductSupplier>();
    public DbSet<Compatibility> Compatibilities => Set<Compatibility>();
    public DbSet<LostDemand> LostDemand => Set<LostDemand>();
    public DbSet<VehicleModel> VehicleModels => Set<VehicleModel>();

    public DbSet<Lot> Lots => Set<Lot>();
    public DbSet<LotPlace> LotPlaces => Set<LotPlace>();
    public DbSet<StockUnit> Units => Set<StockUnit>();
    public DbSet<UnitEvent> UnitEvents => Set<UnitEvent>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<StockMovement> Movements => Set<StockMovement>();
    public DbSet<CycleCount> Counts => Set<CycleCount>();
    public DbSet<CycleCountLine> CountLines => Set<CycleCountLine>();
    public DbSet<Adjustment> Adjustments => Set<Adjustment>();

    public DbSet<Client> Clients => Set<Client>();

    public DbSet<SalesDocument> Sales => Set<SalesDocument>();
    public DbSet<SalesLine> SalesLines => Set<SalesLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<DocumentSend> DocumentSends => Set<DocumentSend>();
    public DbSet<DocumentView> DocumentViews => Set<DocumentView>();
    public DbSet<SpecialOrder> SpecialOrders => Set<SpecialOrder>();

    public DbSet<Return> Returns => Set<Return>();
    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();
    public DbSet<SupplierClaim> SupplierClaims => Set<SupplierClaim>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseLine> PurchaseLines => Set<PurchaseLine>();

    public DbSet<CashSession> CashSessions => Set<CashSession>();
    public DbSet<CashMove> CashMoves => Set<CashMove>();
    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<PartRequest> PartRequests => Set<PartRequest>();
    public DbSet<ApprovalRequest> Approvals => Set<ApprovalRequest>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();
    public DbSet<IdempotencyRecord> Idempotency => Set<IdempotencyRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        // Dinero: numeric(12,2). Las cantidades se marcan aparte como numeric(12,3).
        c.Properties<decimal>().HavePrecision(12, 2);
        c.ComplexProperties<Stamp>();
        c.ComplexProperties<Address>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasPostgresExtension("pg_trgm");
        b.HasPostgresExtension("citext");
        b.ApplyConfigurationsFromAssembly(typeof(AutoStockDbContext).Assembly);
        ApplyEnumConventions(b);
    }

    /// <summary>
    /// Enums como texto en snake_case ("precio_por_autorizar") con un CHECK por columna: agregar un
    /// estado es una migración de una línea y la base rechaza valores desconocidos.
    /// </summary>
    private static void ApplyEnumConventions(ModelBuilder b)
    {
        foreach (var entity in b.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            // Los ids (uuid v7) los pone el dominio al crear el objeto: un hijo nuevo con id ya
            // asignado debe insertarse, no tratarse como existente.
            foreach (var key in entity.FindPrimaryKey()?.Properties ?? [])
                if (key.ClrType == typeof(Guid)) key.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
            foreach (var p in entity.GetDeclaredProperties())
            {
                ConfigureEnum(p, entity, table);
                // Propiedades *Json: jsonb
                if (p.ClrType == typeof(string) && p.Name.EndsWith("Json", StringComparison.Ordinal) && !entity.IsMappedToJson()) p.SetColumnType("jsonb");
            }
            foreach (var cp in entity.GetComplexProperties())
                foreach (var p in cp.ComplexType.GetProperties())
                    ConfigureEnum(p, entity, table);
        }
    }

    private static void ConfigureEnum(IMutableProperty p, IMutableEntityType entity, string? table)
    {
        var type = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
        if (!type.IsEnum) return;
        p.SetValueConverter((ValueConverter)Activator.CreateInstance(typeof(SnakeEnumConverter<>).MakeGenericType(type))!);
        p.SetMaxLength(32);
        if (table is null || entity.IsMappedToJson()) return;
        var column = p.GetColumnName();
        var values = string.Join(",", Enum.GetNames(type).Select(n => $"'{SnakeEnum.ToSnake(n)}'"));
        entity.AddCheckConstraint($"ck_{table}_{column}", $"\"{column}\" IN ({values})");
    }
}

public static class SnakeEnum
{
    public static string ToSnake(string name) => JsonNamingPolicy.SnakeCaseLower.ConvertName(name);
}

public sealed class SnakeEnumConverter<T>() : ValueConverter<T, string>(
    v => SnakeEnum.ToSnake(v.ToString()),
    v => Parse(v)) where T : struct, Enum
{
    private static readonly Dictionary<string, T> Map = Enum.GetValues<T>().ToDictionary(e => SnakeEnum.ToSnake(e.ToString()));
    private static T Parse(string v) => Map[v];
}
