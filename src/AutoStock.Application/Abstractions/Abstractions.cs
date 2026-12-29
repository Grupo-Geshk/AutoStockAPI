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
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AutoStock.Application.Abstractions;

/// <summary>La base de datos vista desde los casos de uso. La implementa Infrastructure (EF Core + PostgreSQL).</summary>
public interface IAppDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<User> Users { get; }
    DbSet<SupportAccount> SupportAccounts { get; }
    DbSet<Session> Sessions { get; }
    DbSet<LoginOtp> LoginOtps { get; }
    DbSet<TrustedDevice> TrustedDevices { get; }
    DbSet<PasswordReset> PasswordResets { get; }

    DbSet<BusinessSettings> Business { get; }
    DbSet<BillingSettings> Billing { get; }
    DbSet<BusinessRules> Rules { get; }
    DbSet<Zone> Zones { get; }
    DbSet<Shelf> Shelves { get; }
    DbSet<Sequence> Sequences { get; }

    DbSet<Category> Categories { get; }
    DbSet<ImportBatch> ImportBatches { get; }
    DbSet<ProductPhoto> ProductPhotos { get; }
    DbSet<Subcategory> Subcategories { get; }
    DbSet<SaleUnit> SaleUnits { get; }
    DbSet<Product> Products { get; }
    DbSet<ProductCode> ProductCodes { get; }
    DbSet<ProductSupplier> ProductSuppliers { get; }
    DbSet<Compatibility> Compatibilities { get; }
    DbSet<LostDemand> LostDemand { get; }
    DbSet<VehicleModel> VehicleModels { get; }

    DbSet<Lot> Lots { get; }
    DbSet<LotPlace> LotPlaces { get; }
    DbSet<StockUnit> Units { get; }
    DbSet<UnitEvent> UnitEvents { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<StockMovement> Movements { get; }
    DbSet<CycleCount> Counts { get; }
    DbSet<CycleCountLine> CountLines { get; }
    DbSet<Adjustment> Adjustments { get; }

    DbSet<Client> Clients { get; }

    DbSet<SalesDocument> Sales { get; }
    DbSet<SalesLine> SalesLines { get; }
    DbSet<Payment> Payments { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<DocumentSend> DocumentSends { get; }
    DbSet<DocumentView> DocumentViews { get; }
    DbSet<SpecialOrder> SpecialOrders { get; }

    DbSet<Return> Returns { get; }
    DbSet<CreditNote> CreditNotes { get; }
    DbSet<SupplierClaim> SupplierClaims { get; }

    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<PurchaseLine> PurchaseLines { get; }

    DbSet<CashSession> CashSessions { get; }
    DbSet<CashMove> CashMoves { get; }
    DbSet<Expense> Expenses { get; }

    DbSet<PartRequest> PartRequests { get; }
    DbSet<ApprovalRequest> Approvals { get; }

    DbSet<AuditEntry> AuditEntries { get; }
    DbSet<OutboxMessage> Outbox { get; }
    DbSet<InboxMessage> Inbox { get; }
    DbSet<IdempotencyRecord> Idempotency { get; }

    DatabaseFacade Database { get; }

    /// <summary>
    /// Deja de seguir las entidades ya guardadas que cumplan la condición. Para procesos largos (la carga
    /// de inventario): sin esto, cada SaveChanges revisa todo lo guardado antes y se vuelve más lento.
    /// </summary>
    void ReleaseTracked(Func<object, bool> which);
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Local al que pertenece una fila ya cargada (columna tenant_id).</summary>
    Guid TenantOf(object entity);
}

/// <summary>
/// Local (tenant) de la petición. Sale del token de la persona; los procesos sin sesión (enlaces
/// públicos, tareas programadas, el panel de control) lo fijan con Use. Todas las consultas se
/// filtran por él y cada fila nueva lo recibe al guardarse.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
    void Use(Guid tenantId);
}

/// <summary>Datos iniciales de un local (configuración, zonas, numeración, categorías). Solo agrega lo que falta.</summary>
public interface ITenantSeeder
{
    Task SeedTenantAsync(CancellationToken ct = default);
}

public interface IClock
{
    DateTimeOffset Now { get; }
}

/// <summary>Quién está haciendo la petición (usuario, Soporte, AutoClient o el sistema).</summary>
public interface ICurrentUser
{
    Actor Actor { get; }
    Guid? UserId { get; }
    Role? Role { get; }
    bool IsSupport { get; }
    bool Can(Permission permission);
    string? Ip { get; }
}

/// <summary>Numeración sin huecos (bloquea la fila de la secuencia hasta el commit).</summary>
public interface ISequenceService
{
    Task<string> NextAsync(string name, CancellationToken ct = default);
    /// <summary>Reserva varios números seguidos con una sola consulta.</summary>
    Task<List<string>> NextManyAsync(string name, int count, CancellationToken ct = default);
}

/// <summary>Ejecuta un caso de uso en una transacción. Si ya hay una abierta, la reutiliza.</summary>
public interface IUnitOfWork
{
    Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken ct = default);
    Task InTransactionAsync(Func<Task> work, CancellationToken ct = default);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public interface ITokenService
{
    string CreateAccessToken(Guid principalId, PrincipalType type, string name, string? email, Role? role, string securityStamp, Guid? tenantId);
    TimeSpan AccessLifetime { get; }
    TimeSpan RefreshLifetime { get; }
    /// <summary>Token aleatorio de 32 bytes en base64url.</summary>
    string NewOpaqueToken();
    /// <summary>SHA-256 en hex: en la base solo se guardan hashes.</summary>
    string Hash(string token);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string html, CancellationToken ct = default);
}

public sealed record FiscalResult(bool Ok, string Status, string? Cufe, string? QrUrl, string? RawResponse, string? Error);

/// <summary>Proveedor de facturación electrónica (PAC). Queda abierto hasta que el cliente lo elija.</summary>
public interface IFiscalProvider
{
    bool IsConfigured { get; }
    Task<FiscalResult> IssueInvoiceAsync(Guid invoiceId, CancellationToken ct = default);
}

public sealed record AutoClientCustomer(string Id, string Name, string? Phone, string? Email, string? Address, List<string> Vehicles);

/// <summary>Lo que AutoStock le pide a AutoClient (Taller).</summary>
public interface IAutoClientGateway
{
    bool IsConfigured { get; }
    Task<IReadOnlyList<AutoClientCustomer>> SearchCustomersAsync(string query, CancellationToken ct = default);
    Task<AutoClientCustomer?> GetCustomerAsync(string id, CancellationToken ct = default);
    Task PublishAsync(string eventType, string payloadJson, CancellationToken ct = default);
}

public interface IPdfRenderer
{
    byte[] RenderClientSheet(Sales.ClientSheet sheet);
}

public sealed class AppOptions
{
    /// <summary>Dirección del front (para los enlaces que se mandan al cliente).</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5174";

    /// <summary>
    /// Código por correo al entrar como Administrador. Sin valor (App__AdminLoginCode vacío) se activa
    /// solo cuando hay correo configurado (Resend__ApiKey); true/false lo fuerza.
    /// </summary>
    public bool? AdminLoginCode { get; set; }
}
