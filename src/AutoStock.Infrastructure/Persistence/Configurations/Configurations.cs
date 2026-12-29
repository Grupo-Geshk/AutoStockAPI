using AutoStock.Domain.Approvals;
using AutoStock.Domain.Audit;
using AutoStock.Domain.Cash;
using AutoStock.Domain.Catalog;
using AutoStock.Domain.Clients;
using AutoStock.Domain.Identity;
using AutoStock.Domain.Inventory;
using AutoStock.Domain.Platform;
using AutoStock.Domain.Purchasing;
using AutoStock.Domain.Returns;
using AutoStock.Domain.Sales;
using AutoStock.Domain.Settings;
using AutoStock.Domain.Workshop;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AutoStock.Infrastructure.Persistence.Configurations;

internal static class B
{
    /// <summary>Cantidades: numeric(12,3) para piezas que se venden por litro o metro.</summary>
    public static PropertyBuilder<decimal> Qty(this PropertyBuilder<decimal> p) => p.HasPrecision(12, 3);
    public static PropertyBuilder<decimal?> Qty(this PropertyBuilder<decimal?> p) => p.HasPrecision(12, 3);
    /// <summary>Costo unitario con 4 decimales.</summary>
    public static PropertyBuilder<decimal> UnitCost(this PropertyBuilder<decimal> p) => p.HasPrecision(12, 4);
    /// <summary>Concurrencia optimista con la columna de sistema xmin de PostgreSQL.</summary>
    public static void Versioned<T>(this EntityTypeBuilder<T> e) where T : class =>
        e.Property<uint>("Version").IsRowVersion().HasColumnName("xmin").HasColumnType("xid");

    /// <summary>Llave natural (código, nombre) que se repite en cada local: la llave es (tenant_id, código).</summary>
    public static void TenantKey<T>(this EntityTypeBuilder<T> e, string key) where T : class
    {
        e.Property<Guid>(AutoStockDbContext.TenantColumn);
        e.HasKey(AutoStockDbContext.TenantColumn, key);
    }
}

// ---- platform ---------------------------------------------------------------------------------

internal sealed class TenantConfig : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> e)
    {
        e.ToTable("tenants", "platform");
        e.Property(x => x.Name).HasMaxLength(120);
        e.Ignore(x => x.IsActive);
    }
}

// ---- identity ---------------------------------------------------------------------------------

internal sealed class UserConfig : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> e)
    {
        e.ToTable("users", "identity");
        e.Property(x => x.Email).HasColumnType("citext");
        e.HasIndex(x => x.Email).IsUnique();
        e.Property(x => x.FullName).HasMaxLength(120);
        e.Versioned();
    }
}

internal sealed class SupportAccountConfig : IEntityTypeConfiguration<SupportAccount>
{
    public void Configure(EntityTypeBuilder<SupportAccount> e)
    {
        e.ToTable("support_accounts", "identity");
        e.Property(x => x.Email).HasColumnType("citext");
        e.HasIndex(x => x.Email).IsUnique();
    }
}

internal sealed class SessionConfig : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> e)
    {
        e.ToTable("sessions", "identity");
        e.HasIndex(x => x.RefreshHash).IsUnique();
        e.HasIndex(x => new { x.PrincipalId, x.RevokedAt });
    }
}

internal sealed class LoginOtpConfig : IEntityTypeConfiguration<LoginOtp>
{
    public void Configure(EntityTypeBuilder<LoginOtp> e) => e.ToTable("login_otps", "identity");
}

internal sealed class TrustedDeviceConfig : IEntityTypeConfiguration<TrustedDevice>
{
    public void Configure(EntityTypeBuilder<TrustedDevice> e)
    {
        e.ToTable("trusted_devices", "identity");
        e.HasIndex(x => new { x.PrincipalId, x.TokenHash });
    }
}

internal sealed class PasswordResetConfig : IEntityTypeConfiguration<PasswordReset>
{
    public void Configure(EntityTypeBuilder<PasswordReset> e)
    {
        e.ToTable("password_resets", "identity");
        e.HasIndex(x => x.TokenHash).IsUnique();
    }
}

// ---- config -----------------------------------------------------------------------------------

internal sealed class BusinessConfig : IEntityTypeConfiguration<BusinessSettings>
{
    public void Configure(EntityTypeBuilder<BusinessSettings> e)
    {
        e.TenantKey(nameof(BusinessSettings.Id));
        e.ToTable("business", "config", t => t.HasCheckConstraint("ck_business_singleton", "id = 1"));
        e.Property(x => x.Id).ValueGeneratedNever();
    }
}

internal sealed class BillingConfig : IEntityTypeConfiguration<BillingSettings>
{
    public void Configure(EntityTypeBuilder<BillingSettings> e)
    {
        e.TenantKey(nameof(BillingSettings.Id));
        e.ToTable("billing", "config", t => t.HasCheckConstraint("ck_billing_singleton", "id = 1"));
        e.Property(x => x.Id).ValueGeneratedNever();
        e.Property(x => x.ItbmsRate).HasPrecision(5, 4);
    }
}

internal sealed class RulesConfig : IEntityTypeConfiguration<BusinessRules>
{
    public void Configure(EntityTypeBuilder<BusinessRules> e)
    {
        e.TenantKey(nameof(BusinessRules.Id));
        e.ToTable("rules", "config", t => t.HasCheckConstraint("ck_rules_singleton", "id = 1"));
        e.Property(x => x.Id).ValueGeneratedNever();
        e.Property(x => x.PriceLimitPct).HasPrecision(5, 4);
        e.Property(x => x.SpecialOrderMinDepositPct).HasPrecision(5, 4);
    }
}

internal sealed class ZoneConfig : IEntityTypeConfiguration<Zone>
{
    public void Configure(EntityTypeBuilder<Zone> e)
    {
        e.ToTable("zones", "config");
        e.TenantKey(nameof(Zone.Code));
        e.Property(x => x.Code).HasMaxLength(4);
        e.Ignore(x => x.IsBase);
    }
}

internal sealed class ShelfConfig : IEntityTypeConfiguration<Shelf>
{
    public void Configure(EntityTypeBuilder<Shelf> e)
    {
        e.ToTable("shelves", "config");
        e.TenantKey(nameof(Shelf.Code));
        e.Property(x => x.Code).HasMaxLength(8);
        e.Property(x => x.Levels).HasDefaultValue(1);
        e.Ignore(x => x.Zone);
        e.Ignore(x => x.Bodega);
    }
}

internal sealed class SequenceConfig : IEntityTypeConfiguration<Sequence>
{
    public void Configure(EntityTypeBuilder<Sequence> e)
    {
        e.ToTable("sequences", "config");
        e.TenantKey(nameof(Sequence.Name));
    }
}

// ---- catalog ----------------------------------------------------------------------------------

internal sealed class CategoryConfig : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> e)
    {
        e.ToTable("categories", "catalog");
        e.TenantKey(nameof(Category.Id));
        e.Property(x => x.Id).HasMaxLength(60);
        e.OwnsMany(x => x.Fields, f => f.ToJson());
        e.HasMany(x => x.Subs).WithOne().HasForeignKey(AutoStockDbContext.TenantColumn, nameof(Subcategory.CategoryId)).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductPhotoConfig : IEntityTypeConfiguration<ProductPhoto>
{
    public void Configure(EntityTypeBuilder<ProductPhoto> e)
    {
        e.ToTable("product_photos", "catalog");
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        e.HasIndex(x => new { x.ProductId, x.Sort });
        e.Property(x => x.ContentType).HasMaxLength(20);
        e.Property(x => x.ThumbType).HasMaxLength(20);
        e.Property(x => x.ByName).HasMaxLength(120);
    }
}

internal sealed class ImportBatchConfig : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> e)
    {
        e.ToTable("import_batches", "catalog");
        e.HasIndex(x => x.Number).IsUnique();
        e.Property(x => x.Number).HasMaxLength(20);
        e.Property(x => x.FileName).HasMaxLength(200);
        e.Property(x => x.PlanHash).HasMaxLength(64);
        e.HasIndex(x => x.PlanHash);
        e.HasIndex(x => x.GroupId);
        e.Property(x => x.Units).Qty();
        e.Property(x => x.Value).HasPrecision(14, 2);
    }
}

internal sealed class SubcategoryConfig : IEntityTypeConfiguration<Subcategory>
{
    public void Configure(EntityTypeBuilder<Subcategory> e)
    {
        e.ToTable("subcategories", "catalog");
        e.TenantKey(nameof(Subcategory.Id));
        e.Property(x => x.Id).HasMaxLength(60);
        e.OwnsMany(x => x.Fields, f => f.ToJson());
    }
}

internal sealed class SaleUnitConfig : IEntityTypeConfiguration<SaleUnit>
{
    public void Configure(EntityTypeBuilder<SaleUnit> e)
    {
        e.ToTable("sale_units", "catalog");
        e.TenantKey(nameof(SaleUnit.Name));
    }
}

internal sealed class ProductConfig : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> e)
    {
        e.ToTable("products", "catalog", t =>
        {
            t.HasCheckConstraint("ck_products_price", "price >= 0 AND cost >= 0 AND min_qty >= 0");
            t.HasCheckConstraint("ck_products_active_price", "status <> 'activo' OR price > 0");
        });
        e.Property(x => x.Key).HasMaxLength(20);
        e.HasIndex(x => x.Key).IsUnique();
        e.HasIndex(x => x.FamilyCode);
        e.HasIndex(x => x.Barcode);
        e.HasIndex(x => x.CategoryId);
        e.HasIndex(x => x.Name).HasMethod("gin").HasOperators("gin_trgm_ops");
        e.Property(x => x.Cost).UnitCost();
        e.Property(x => x.MinQty).Qty();
        // Categoría, subcategoría y unidad de venta son del mismo local que la pieza
        e.Property<Guid>(AutoStockDbContext.TenantColumn);
        e.HasOne<Category>().WithMany().HasForeignKey(AutoStockDbContext.TenantColumn, nameof(Product.CategoryId)).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Subcategory>().WithMany().HasForeignKey(AutoStockDbContext.TenantColumn, nameof(Product.SubcategoryId)).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<SaleUnit>().WithMany().HasForeignKey(AutoStockDbContext.TenantColumn, nameof(Product.SaleUnit)).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Codes).WithOne().HasForeignKey(c => c.ProductId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Suppliers).WithOne().HasForeignKey(s => s.ProductId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Compatibilities).WithOne().HasForeignKey(c => c.ProductId).OnDelete(DeleteBehavior.Cascade);
        e.Versioned();
    }
}

internal sealed class ProductCodeConfig : IEntityTypeConfiguration<ProductCode>
{
    public void Configure(EntityTypeBuilder<ProductCode> e)
    {
        e.ToTable("product_codes", "catalog");
        e.HasIndex(x => x.CodeNorm).HasMethod("gin").HasOperators("gin_trgm_ops");
        e.HasIndex(x => new { x.ProductId, x.CodeNorm, x.Kind, x.SupplierId }).IsUnique().AreNullsDistinct(false);
        e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductSupplierConfig : IEntityTypeConfiguration<ProductSupplier>
{
    public void Configure(EntityTypeBuilder<ProductSupplier> e)
    {
        e.ToTable("product_suppliers", "catalog");
        e.HasKey(x => new { x.ProductId, x.SupplierId });
        e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CompatibilityConfig : IEntityTypeConfiguration<Compatibility>
{
    public void Configure(EntityTypeBuilder<Compatibility> e)
    {
        e.ToTable("compatibilities", "catalog");
        e.HasIndex(x => new { x.Make, x.Model });
        e.HasOne<Compatibility>().WithMany().HasForeignKey(x => x.SupersedesId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LostDemandConfig : IEntityTypeConfiguration<LostDemand>
{
    public void Configure(EntityTypeBuilder<LostDemand> e)
    {
        e.ToTable("lost_demand", "catalog");
        e.HasIndex(x => x.QueryNorm).IsUnique();
    }
}

internal sealed class VehicleModelConfig : IEntityTypeConfiguration<VehicleModel>
{
    public void Configure(EntityTypeBuilder<VehicleModel> e)
    {
        e.ToTable("vehicle_models", "catalog");
        e.HasIndex(x => new { x.Make, x.Model }).IsUnique();
    }
}

// ---- inventory --------------------------------------------------------------------------------

internal sealed class LotConfig : IEntityTypeConfiguration<Lot>
{
    public void Configure(EntityTypeBuilder<Lot> e)
    {
        e.ToTable("lots", "inventory");
        e.HasIndex(x => x.Number).IsUnique();
        e.HasIndex(x => new { x.ProductId, x.ReceivedAt });
        e.Property(x => x.UnitCost).UnitCost();
        e.Property(x => x.QtyIn).Qty();
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Places).WithOne().HasForeignKey(p => p.LotId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LotPlaceConfig : IEntityTypeConfiguration<LotPlace>
{
    public void Configure(EntityTypeBuilder<LotPlace> e)
    {
        // Existencias por grupo y ubicación: nunca negativas
        e.ToTable("lot_places", "inventory", t => t.HasCheckConstraint("ck_lot_places_qty", "qty >= 0"));
        e.HasKey(x => new { x.LotId, x.Code });
        e.Property(x => x.Code).HasMaxLength(12);
        e.Property(x => x.Qty).Qty();
        e.HasIndex(x => x.Code);
    }
}

internal sealed class StockUnitConfig : IEntityTypeConfiguration<StockUnit>
{
    public void Configure(EntityTypeBuilder<StockUnit> e)
    {
        e.ToTable("stock_units", "inventory");
        e.HasIndex(x => x.Code).IsUnique();
        e.HasIndex(x => new { x.ProductId, x.Status });
        e.HasOne<Lot>().WithMany().HasForeignKey(x => x.LotId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UnitEventConfig : IEntityTypeConfiguration<UnitEvent>
{
    public void Configure(EntityTypeBuilder<UnitEvent> e)
    {
        e.ToTable("unit_events", "inventory");
        e.HasIndex(x => x.UnitId);
        e.HasOne<StockUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ReservationConfig : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> e)
    {
        e.ToTable("reservations", "inventory", t => t.HasCheckConstraint("ck_reservations_qty", "qty > 0"));
        e.Property(x => x.Qty).Qty();
        e.HasIndex(x => new { x.ProductId, x.ReleasedAt });
        e.HasIndex(x => x.SourceId);
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MovementConfig : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> e)
    {
        e.ToTable("stock_movements", "inventory");
        e.Property(x => x.Qty).Qty();
        e.Ignore(x => x.Number);
        e.HasIndex(x => new { x.ProductId, x.At });
        e.HasIndex(x => x.Ref);
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CountConfig : IEntityTypeConfiguration<CycleCount>
{
    public void Configure(EntityTypeBuilder<CycleCount> e)
    {
        e.ToTable("cycle_counts", "inventory");
        e.HasIndex(x => x.Number).IsUnique();
        e.HasIndex(x => x.Shelf).IsUnique().HasFilter("status = 'en_curso'");
        e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.CountId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CountLineConfig : IEntityTypeConfiguration<CycleCountLine>
{
    public void Configure(EntityTypeBuilder<CycleCountLine> e)
    {
        e.ToTable("cycle_count_lines", "inventory");
        e.Property(x => x.System).Qty();
        e.Property(x => x.Counted).Qty();
        e.Property(x => x.Recount).Qty();
        e.Ignore(x => x.Final);
        e.Ignore(x => x.Diff);
        e.HasIndex(x => new { x.CountId, x.Index }).IsUnique();
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AdjustmentConfig : IEntityTypeConfiguration<Adjustment>
{
    public void Configure(EntityTypeBuilder<Adjustment> e)
    {
        e.ToTable("adjustments", "inventory");
        e.HasIndex(x => x.Number).IsUnique();
        e.Property(x => x.System).Qty();
        e.Property(x => x.Counted).Qty();
        e.Ignore(x => x.Diff);
        e.HasIndex(x => x.CountId);
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        e.Versioned();
    }
}

// ---- clients ----------------------------------------------------------------------------------

internal sealed class ClientConfig : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> e)
    {
        e.ToTable("clients", "clients");
        e.HasIndex(x => x.Code).IsUnique();
        e.HasIndex(x => x.Doc);
        e.HasIndex(x => x.AutoclientId).IsUnique().HasFilter("autoclient_id IS NOT NULL");
        e.HasIndex(x => x.Name).HasMethod("gin").HasOperators("gin_trgm_ops");
        e.ComplexProperty(x => x.Address);
    }
}

// ---- sales ------------------------------------------------------------------------------------

internal sealed class SalesDocumentConfig : IEntityTypeConfiguration<SalesDocument>
{
    public void Configure(EntityTypeBuilder<SalesDocument> e)
    {
        e.ToTable("documents", "sales", t =>
        {
            t.HasCheckConstraint("ck_documents_totals", "total >= 0 AND discount >= 0 AND discount <= gross");
            t.HasCheckConstraint("ck_documents_sale_number", "status <> 'facturada' OR sale_number IS NOT NULL");
        });
        e.HasIndex(x => x.QuoteNumber).IsUnique();
        e.HasIndex(x => x.SaleNumber).IsUnique().HasFilter("sale_number IS NOT NULL");
        e.HasIndex(x => x.ShareToken).IsUnique().HasFilter("share_token IS NOT NULL");
        e.HasIndex(x => new { x.Status, x.ValidUntil });
        e.HasIndex(x => x.ClientId);
        e.Property(x => x.DiscountValue).HasPrecision(12, 2);
        e.Ignore(x => x.Number);
        e.HasOne<Client>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.DocumentId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Payments).WithOne().HasForeignKey(p => p.DocumentId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Sends).WithOne().HasForeignKey(s => s.DocumentId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Views).WithOne().HasForeignKey(v => v.DocumentId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Invoice).WithOne().HasForeignKey<Invoice>(i => i.DocumentId).OnDelete(DeleteBehavior.Restrict);
        e.Navigation(x => x.Views).AutoInclude(false);
        e.Ignore(x => x.ActivePayments);
        e.Versioned();
    }
}

internal sealed class SalesLineConfig : IEntityTypeConfiguration<SalesLine>
{
    public void Configure(EntityTypeBuilder<SalesLine> e)
    {
        e.ToTable("lines", "sales", t => t.HasCheckConstraint("ck_lines_qty", "qty > 0 AND price >= 0"));
        e.Property(x => x.Qty).Qty();
        e.Property(x => x.Cost).UnitCost();
        e.Ignore(x => x.LineTotal);
        e.HasIndex(x => new { x.DocumentId, x.LineNo }).IsUnique();
        e.HasIndex(x => x.ProductId);
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PaymentConfig : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> e)
    {
        e.ToTable("payments", "sales", t => t.HasCheckConstraint("ck_payments_amount", "amount > 0"));
        e.HasIndex(x => x.CashSessionId);
        e.HasOne<CashSession>().WithMany().HasForeignKey(x => x.CashSessionId).OnDelete(DeleteBehavior.Restrict);
        e.ComplexProperty(x => x.VerifiedStamp);
        e.ComplexProperty(x => x.Rejected);
    }
}

internal sealed class InvoiceConfig : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> e)
    {
        e.ToTable("invoices", "sales");
        e.HasIndex(x => x.Number).IsUnique();
        e.HasIndex(x => x.Token).IsUnique();
        e.HasIndex(x => x.DocumentId).IsUnique();
    }
}

internal sealed class DocumentSendConfig : IEntityTypeConfiguration<DocumentSend>
{
    public void Configure(EntityTypeBuilder<DocumentSend> e) => e.ToTable("document_sends", "sales");
}

internal sealed class DocumentViewConfig : IEntityTypeConfiguration<DocumentView>
{
    public void Configure(EntityTypeBuilder<DocumentView> e) => e.ToTable("document_views", "sales");
}

internal sealed class SpecialOrderConfig : IEntityTypeConfiguration<SpecialOrder>
{
    public void Configure(EntityTypeBuilder<SpecialOrder> e)
    {
        e.ToTable("special_orders", "sales");
        e.HasIndex(x => x.Number).IsUnique();
        e.Ignore(x => x.Deposit);
        e.Ignore(x => x.Balance);
        e.HasOne<Client>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Payments).WithOne().HasForeignKey(p => p.OrderId).OnDelete(DeleteBehavior.Restrict);
        e.Versioned();
    }
}

internal sealed class SpecialOrderPaymentConfig : IEntityTypeConfiguration<SpecialOrderPayment>
{
    public void Configure(EntityTypeBuilder<SpecialOrderPayment> e)
    {
        e.ToTable("special_order_payments", "sales", t => t.HasCheckConstraint("ck_special_order_payments_amount", "amount > 0"));
        e.HasOne<CashSession>().WithMany().HasForeignKey(x => x.CashSessionId).OnDelete(DeleteBehavior.Restrict);
    }
}

// ---- returns ----------------------------------------------------------------------------------

internal sealed class ReturnConfig : IEntityTypeConfiguration<Return>
{
    public void Configure(EntityTypeBuilder<Return> e)
    {
        e.ToTable("returns", "returns");
        e.HasIndex(x => x.Number).IsUnique();
        e.Property(x => x.Qty).Qty();
        e.HasIndex(x => x.DocumentId);
        e.HasOne<SalesDocument>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        e.ComplexProperty(x => x.VerifiedStamp);
        e.Versioned();
    }
}

internal sealed class CreditNoteConfig : IEntityTypeConfiguration<CreditNote>
{
    public void Configure(EntityTypeBuilder<CreditNote> e)
    {
        e.ToTable("credit_notes", "returns");
        e.HasIndex(x => x.Number).IsUnique();
        e.HasOne<Return>().WithMany().HasForeignKey(x => x.ReturnId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SupplierClaimConfig : IEntityTypeConfiguration<SupplierClaim>
{
    public void Configure(EntityTypeBuilder<SupplierClaim> e)
    {
        e.ToTable("supplier_claims", "returns");
        e.HasIndex(x => x.Number).IsUnique();
        e.Property(x => x.Qty).Qty();
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
    }
}

// ---- purchasing -------------------------------------------------------------------------------

internal sealed class SupplierConfig : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> e)
    {
        e.ToTable("suppliers", "purchasing");
        e.HasIndex(x => x.Code).IsUnique();
        e.Property(x => x.Rating).HasPrecision(3, 1);
    }
}

internal sealed class PurchaseOrderConfig : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> e)
    {
        e.ToTable("purchase_orders", "purchasing");
        e.HasIndex(x => x.Number).IsUnique();
        e.Ignore(x => x.Total);
        e.Ignore(x => x.IsOpenForReceiving);
        e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
        e.Versioned();
    }
}

internal sealed class PurchaseLineConfig : IEntityTypeConfiguration<PurchaseLine>
{
    public void Configure(EntityTypeBuilder<PurchaseLine> e)
    {
        e.ToTable("purchase_lines", "purchasing", t => t.HasCheckConstraint("ck_purchase_lines_received", "received >= 0 AND received <= qty"));
        e.Property(x => x.Qty).Qty();
        e.Property(x => x.Received).Qty();
        e.Property(x => x.Price).UnitCost();
        e.Ignore(x => x.Pending);
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

// ---- cash -------------------------------------------------------------------------------------

internal sealed class CashSessionConfig : IEntityTypeConfiguration<CashSession>
{
    public void Configure(EntityTypeBuilder<CashSession> e)
    {
        e.ToTable("sessions", "cash");
        e.HasIndex(x => x.Number).IsUnique();
        // Una sola caja abierta a la vez
        e.HasIndex(x => x.Status).IsUnique().HasFilter("status = 'abierta'").HasDatabaseName("ux_sessions_one_open");
        e.Versioned();
    }
}

internal sealed class CashMoveConfig : IEntityTypeConfiguration<CashMove>
{
    public void Configure(EntityTypeBuilder<CashMove> e)
    {
        e.ToTable("moves", "cash", t => t.HasCheckConstraint("ck_moves_amount", "amount > 0"));
        e.HasIndex(x => x.Number).IsUnique();
        e.HasIndex(x => x.SessionId);
        e.HasOne<CashSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
        e.Ignore(x => x.IsIn);
        e.Versioned();
    }
}

internal sealed class ExpenseConfig : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> e)
    {
        e.ToTable("expenses", "cash", t => t.HasCheckConstraint("ck_expenses_amount", "amount > 0 AND share_pct BETWEEN 0 AND 100"));
        e.HasIndex(x => x.Number).IsUnique();
        e.Property(x => x.SharePct).HasPrecision(5, 2);
        e.HasOne<CashSession>().WithMany().HasForeignKey(x => x.CashSessionId).OnDelete(DeleteBehavior.Restrict);
        e.Versioned();
    }
}

// ---- workshop, approvals, audit ---------------------------------------------------------------

internal sealed class PartRequestConfig : IEntityTypeConfiguration<PartRequest>
{
    public void Configure(EntityTypeBuilder<PartRequest> e)
    {
        e.ToTable("part_requests", "workshop");
        e.HasIndex(x => x.Number).IsUnique();
        e.HasIndex(x => x.WorkOrder);
        e.Property(x => x.Qty).Qty();
        e.Property(x => x.UnitCost).UnitCost();
        e.Ignore(x => x.Cost);
        e.Ignore(x => x.CountsForOrder);
        e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        e.Versioned();
    }
}

internal sealed class ApprovalConfig : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> e)
    {
        e.ToTable("requests", "approvals");
        e.HasIndex(x => new { x.Status, x.RequestedAt });
        e.HasIndex(x => x.SubjectId);
        e.Ignore(x => x.SelfApproved);
        e.Versioned();
    }
}

internal sealed class AuditEntryConfig : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> e)
    {
        e.ToTable("entries", "audit");
        e.Property(x => x.Before).HasColumnType("jsonb");
        e.Property(x => x.After).HasColumnType("jsonb");
        e.HasIndex(x => new { x.Area, x.At });
        e.HasIndex(x => x.EntityRef);
    }
}

internal sealed class OutboxConfig : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> e)
    {
        e.ToTable("outbox", "integration");
        e.Property(x => x.Payload).HasColumnType("jsonb");
        e.HasIndex(x => x.NextAttemptAt).HasFilter("processed_at IS NULL");
    }
}

internal sealed class InboxConfig : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> e)
    {
        e.ToTable("inbox", "integration");
        e.TenantKey(nameof(InboxMessage.MessageId));
    }
}

internal sealed class IdempotencyConfig : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> e)
    {
        e.ToTable("idempotency", "integration");
        e.TenantKey(nameof(IdempotencyRecord.Key));
        e.HasIndex(x => x.CreatedAt);
    }
}
