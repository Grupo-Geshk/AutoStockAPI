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
using AutoStock.Domain.Platform;
using AutoStock.Domain.Purchasing;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Settings;
using AutoStock.Domain.Workshop;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AutoStock.Infrastructure.Persistence;

/// <summary>
/// Base de datos de Auto Stock (PostgreSQL). Un esquema por módulo, nombres en snake_case,
/// estados como texto con CHECK, dinero en numeric(12,2) y cantidades en numeric(12,3).
/// </summary>
public sealed class AutoStockDbContext : DbContext, IAppDbContext
{
    private readonly ITenantContext? tenant;

    public AutoStockDbContext(DbContextOptions<AutoStockDbContext> options, ITenantContext? tenant = null) : base(options)
    {
        this.tenant = tenant;
        ChangeTracker.Tracked += (_, e) => { if (!e.FromQuery && e.Entry.State == EntityState.Added) StampTenant(e.Entry); };
        ChangeTracker.StateChanged += (_, e) => { if (e.NewState == EntityState.Added) StampTenant(e.Entry); };
        SavingChanges += (_, _) =>
        {
            foreach (var x in ChangeTracker.Entries().Where(x => x.State == EntityState.Added)) StampTenant(x);
        };
    }

    /// <summary>Cada fila nueva del negocio recibe el local de la petición. Sin local no se puede guardar.</summary>
    private void StampTenant(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
    {
        if (!IsTenantOwned(entry.Metadata)) return;
        var prop = entry.Property(TenantColumn);
        if (prop.CurrentValue is Guid g && g != Guid.Empty) return;
        var id = CurrentTenantId;
        if (id != Guid.Empty) prop.CurrentValue = entry.Metadata.ClrType == typeof(AuditEntry) ? (Guid?)id : id;
        else if (entry.Metadata.ClrType != typeof(AuditEntry))
            throw new InvalidOperationException($"No hay local (tenant) para guardar {entry.Metadata.ClrType.Name}.");
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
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
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ProductPhoto> ProductPhotos => Set<ProductPhoto>();

    public void ReleaseTracked(Func<object, bool> which)
    {
        foreach (var e in ChangeTracker.Entries().Where(e => e.State == EntityState.Unchanged && which(e.Entity)).ToList())
            e.State = EntityState.Detached;
    }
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
        ApplyTenancy(b);
        ApplyEnumConventions(b);
    }

    // ---- Multi-tenant -------------------------------------------------------------------------

    public const string TenantColumn = "TenantId";

    /// <summary>Local de esta petición. Sin local (Guid.Empty) las consultas del negocio no devuelven nada.</summary>
    public Guid CurrentTenantId => tenant?.TenantId ?? Guid.Empty;

    public Guid TenantOf(object entity) => Entry(entity).Property(TenantColumn).CurrentValue as Guid? ?? Guid.Empty;

    /// <summary>Tablas que no son de un local: los locales mismos, el superadmin, las sesiones (llevan al usuario) y los vehículos de referencia.</summary>
    public static readonly HashSet<Type> Global =
        [typeof(Tenant), typeof(SupportAccount), typeof(Session), typeof(LoginOtp), typeof(TrustedDevice), typeof(PasswordReset), typeof(VehicleModel)];

    /// <summary>Índices únicos que siguen siendo únicos en todo el sistema (el correo decide el local al entrar).</summary>
    private static readonly HashSet<(Type, string)> GlobalUnique = [(typeof(User), nameof(User.Email))];

    public static bool IsTenantOwned(IReadOnlyEntityType t) => !t.IsOwned() && !Global.Contains(t.ClrType);

    /// <summary>
    /// Cada tabla del negocio recibe tenant_id (FK a platform.tenants), sus índices únicos pasan a ser
    /// únicos por local y todas las consultas llevan el filtro del local actual.
    /// </summary>
    private void ApplyTenancy(ModelBuilder b)
    {
        foreach (var entity in b.Model.GetEntityTypes().Where(IsTenantOwned).ToList())
        {
            var builder = b.Entity(entity.ClrType);
            // La auditoría acepta filas sin local (acciones del superadmin fuera de un local)
            var nullable = entity.ClrType == typeof(AuditEntry);
            // Se llena al agregar la fila (StampTenant), con el local de la petición
            builder.Property(nullable ? typeof(Guid?) : typeof(Guid), TenantColumn).ValueGeneratedNever();
            builder.HasOne(typeof(Tenant)).WithMany().HasForeignKey(TenantColumn).OnDelete(DeleteBehavior.Restrict).IsRequired(!nullable);

            var tenantProp = entity.FindProperty(TenantColumn)!;
            foreach (var ix in entity.GetIndexes().Where(i => i.IsUnique && !i.Properties.Contains(tenantProp)).ToList())
            {
                if (ix.Properties.Count == 1 && GlobalUnique.Contains((entity.ClrType, ix.Properties[0].Name))) continue;
                // Ids (uuid) ya son únicos en todo el sistema; los códigos y números se repiten entre locales
                if (ix.Properties.All(x => (Nullable.GetUnderlyingType(x.ClrType) ?? x.ClrType) == typeof(Guid))) continue;
                var props = new List<IMutableProperty> { tenantProp };
                props.AddRange(ix.Properties);
                var name = ix.GetDatabaseName();
                var filter = ix.GetFilter();
                var nullsDistinct = ix.GetAreNullsDistinct();
                var explicitName = ix[RelationalAnnotationNames.Name] as string;
                entity.RemoveIndex(ix);
                var nx = entity.AddIndex(props);
                nx.IsUnique = true;
                if (filter is not null) nx.SetFilter(filter);
                if (nullsDistinct is not null) nx.SetAreNullsDistinct(nullsDistinct);
                if (explicitName is not null) nx.SetDatabaseName(explicitName);
            }
            if (!nullable) builder.HasIndex(TenantColumn);

            // Filtro: solo las filas del local actual
            var type = nullable ? typeof(Guid?) : typeof(Guid);
            var p = Expression.Parameter(entity.ClrType, "e");
            var column = Expression.Call(typeof(EF), nameof(EF.Property), [type], p, Expression.Constant(TenantColumn));
            Expression current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            if (nullable) current = Expression.Convert(current, type);
            builder.HasQueryFilter(Expression.Lambda(Expression.Equal(column, current), p));
        }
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
