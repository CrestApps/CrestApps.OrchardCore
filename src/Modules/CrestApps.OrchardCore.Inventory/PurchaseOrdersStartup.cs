using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Drivers;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Navigation;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Orders stock from suppliers and receives it at a location.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
public sealed class PurchaseOrdersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<PurchaseOrderMigrations>()
            .AddIndexProvider<PurchaseOrderIndexProvider>();
        services.AddNumberSequence();
        services.AddScoped<IPurchaseOrderStore, PurchaseOrderStore>();
        services.AddScoped<PurchaseOrderReceiver>();
        services.AddScoped<PurchaseOrderOrdering>();
        services.AddAdminLists();
        services.AddScoped<PurchaseOrderEditor>();
        services.AddScoped<IPurchaseCurrencyProvider, PurchaseCurrencyProvider>();
        services.AddDisplayDriver<PurchaseOrder, PurchaseOrderDisplayDriver>();
        services.AddDisplayDriver<PurchaseOrderEditViewModel, PurchaseOrderEditDisplayDriver>();
        services.AddNavigationProvider<PurchaseOrdersAdminMenu>();
    }

    public override void Configure(Microsoft.AspNetCore.Builder.IApplicationBuilder app, Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddStockItemSearchEndpoint();
}
