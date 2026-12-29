using AutoStock.Application.Approvals;
using AutoStock.Application.Cash;
using AutoStock.Application.Catalog;
using AutoStock.Application.Clients;
using AutoStock.Application.History;
using AutoStock.Application.Identity;
using AutoStock.Application.Inventory;
using AutoStock.Application.Purchasing;
using AutoStock.Application.Returns;
using AutoStock.Application.Sales;
using AutoStock.Application.Settings;
using AutoStock.Application.Workshop;
using Microsoft.Extensions.DependencyInjection;

namespace AutoStock.Application;

public static class DependencyInjection
{
    /// <summary>Casos de uso: un servicio por módulo, uno por petición (comparten la transacción).</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<StockEngine>();
        services.AddScoped<InventoryService>();
        services.AddScoped<CountService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<ImportService>();
        services.AddScoped<InitialLoadService>();
        services.AddScoped<PhotoService>();
        services.AddScoped<SalesService>();
        services.AddScoped<PublicDocuments>();
        services.AddScoped<SpecialOrderService>();
        services.AddScoped<ReturnService>();
        services.AddScoped<PurchaseService>();
        services.AddScoped<CashService>();
        services.AddScoped<WorkshopService>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<ClientService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<IdentityService>();
        services.AddScoped<Platform.PlatformService>();
        services.AddScoped<HistoryService>();
        services.AddScoped<DashboardService>();
        return services;
    }
}
