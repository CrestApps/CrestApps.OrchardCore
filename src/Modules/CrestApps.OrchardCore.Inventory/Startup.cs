using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Webhooks;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.ContentTransfer;
using CrestApps.OrchardCore.Inventory.BackgroundTasks;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Deployments;
using CrestApps.OrchardCore.Inventory.Drivers;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Inventory.Navigation;
using CrestApps.OrchardCore.Inventory.Recipes;
using CrestApps.OrchardCore.Inventory.Reports;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Inventory.Workflows;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Products.Core.Transfer;
using CrestApps.OrchardCore.Inventory.Api;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Inventory;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        // Stock items and movements live in their own YesSql collection, which has to be declared for them to be stored.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(InventoryConstants.CollectionName));
        services.AddDataMigration<InventoryMigrations>()
            .AddIndexProvider<StockItemIndexProvider>()
            .AddIndexProvider<StockMovementIndexProvider>()
            .AddIndexProvider<StockReservationIndexProvider>()
            .AddIndexProvider<StockLocationIndexProvider>();

        services.AddScoped<IStockItemStore, StockItemStore>();
        services.AddScoped<IStockMovementStore, StockMovementStore>();
        services.AddScoped<IInventoryService, DefaultInventoryService>();
        services.AddStockTransfer();

        services.AddScoped<StockLocationStore>();
        services.AddScoped<ICatalog<StockLocation>>(serviceProvider => serviceProvider.GetRequiredService<StockLocationStore>());
        services.AddScoped<InventoryLocationService>();
        services.AddScoped<IInventoryLocationService>(serviceProvider => serviceProvider.GetRequiredService<InventoryLocationService>());
        services.AddScoped<InventoryProductSynchronizer>();
        services.AddScoped<InventorySyncService>();
        services.AddScoped<StockCountImporter>();

        // Running low, selling out and coming back are told to the stock level handlers once the change is committed.
        services.AddScoped<StockLevelTracker>();
        services.AddScoped<IStockLevelObserver>(serviceProvider => serviceProvider.GetRequiredService<StockLevelTracker>());
        services.AddScoped<StockLevelDispatcher>();

        // The cart, product pages and listings ask what can be bought.
        services.AddScoped<IProductAvailabilityProvider, InventoryAvailabilityProvider>();

        services.AddContentPart<InventoryPart>()
            .UseDisplayDriver<InventoryPartDisplayDriver>();

        // Stock items follow their products as they are saved.
        services.AddScoped<IContentHandler, InventoryContentHandler>();

        // The rows of the inventory admin list.
        services.AddDisplayDriver<StockItem, StockItemDisplayDriver>();
        services.AddDisplayDriver<StockMovementRow, StockMovementRowDisplayDriver>();

        services.AddSiteDisplayDriver<InventorySettingsDisplayDriver>();

        // Lets a role with Manage inventory, but no site-settings permission, open Settings > Commerce > Inventory.
        services.AddSiteSettingsPermission(InventoryConstants.SettingsGroupId, InventoryPermissions.ManageInventory);
        services.AddPermissionProvider<InventoryPermissionsProvider>();
        services.AddNavigationProvider<InventoryAdminMenu>();
    }
}

/// <summary>
/// Checks an order's stock again before its payment starts, so a buyer whose hold ran out isn't charged for units that
/// were sold since.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders, CheckoutConstants.Features.Area)]
public sealed class CheckoutStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ICheckoutPaymentGate, InventoryHoldPaymentGate>();
}

/// <summary>
/// The order integration, registered only when the Orders feature is on, so Inventory runs without the store: holds
/// stock for orders while they are paid for, sells it when they are paid, and releases it otherwise, and gives the
/// site's own locations to order returns and shipping as the places orders are fulfilled from.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders)]
public sealed class OrdersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IFulfillmentLocationProvider>(serviceProvider => serviceProvider.GetRequiredService<InventoryLocationService>());
        services.AddScoped<IOrderEventHandler, InventoryOrderEventHandler>();
        services.AddSingleton<IBackgroundTask, ExpiredStockHoldsBackgroundTask>();

        // The serial numbers of orders, which do nothing unless Serial and Lot Tracking is on: an order nobody ships
        // hands over its serialized units when it is paid, and an order returned, or canceled or refunded with its
        // stock put back, puts their serial numbers back in stock.
        services.TryAddScoped<SerialOrderSales>();
        services.AddScoped<IOrderEventHandler, SerialOrderEventHandler>();
    }
}

/// <summary>
/// The serial numbers of shipments, when Serial and Lot Tracking is on: a picker on the shipment form, the units
/// received first for a line left empty, the units issued to the order line and the buyer when the shipment leaves, and
/// back in stock when it comes back.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders, ShippingConstants.Features.Shipping)]
public sealed class OrderShippingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<SerialShipmentHandler>();
        services.AddScoped<IShipmentEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SerialShipmentHandler>());
        services.AddScoped<IShipmentSerialNumbers>(serviceProvider => serviceProvider.GetRequiredService<SerialShipmentHandler>());
        services.Configure<SerialNumberSearchOptions>(options => options.Permissions.Add(ShippingPermissions.FulfillOrders));
    }
}

/// <summary>
/// Imports and exports how a product's stock is kept, and how many are available, with Content Transfer.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<InventoryCountApplier>();
        services.AddContentPartImportHandler<InventoryPart, InventoryPartContentImportHandler>();
    }
}

/// <summary>
/// Works out a bundle's stock from its parts, and refreshes the bundles a product is in when its stock changes.
/// </summary>
[RequireFeatures(ProductConstants.Feature.Bundles)]
public sealed class BundlesStartup : StartupBase
{
    // Before the main startup, so bundles are answered for before the stock items.
    public override int Order => -10;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<InventoryAvailabilityProvider>();
        services.AddScoped<IProductAvailabilityProvider, BundleAvailabilityProvider>();
        services.AddScoped<IStockLevelHandler, BundleSearchIndexHandler>();
    }
}

/// <summary>
/// Says in product search records what is in stock, for the listings' "In stock" filter, and keeps it current.
/// </summary>
[RequireFeatures(ProductConstants.Feature.Listing)]
public sealed class ListingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IProductSearchDocumentContributor, InventorySearchDocumentContributor>();
        services.AddScoped<IStockLevelHandler, StockSearchIndexHandler>();
    }
}

/// <summary>
/// Builds the product feeds again when stock changes, since they show each product's availability and units left.
/// </summary>
[RequireFeatures(ProductConstants.Feature.Feeds)]
public sealed class ProductFeedsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IStockLevelHandler, ProductFeedStockHandler>();
}

/// <summary>
/// Notifies the chosen roles when a product runs low or sells out.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IStockLevelHandler, LowStockNotificationHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<LowStockEvent, LowStockEventDisplayDriver>();
        services.AddScoped<IStockLevelHandler, LowStockWorkflowHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<StockStep>();
        services.AddRecipeExecutionStep<StockLocationsStep>();
        services.AddScoped<IRecipeStep, StockLocationsRecipeStepSchema>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<StockDeploymentSource, StockDeploymentStep, StockDeploymentStepDisplayDriver>();
        services.AddDeployment<StockLocationsDeploymentSource, StockLocationsDeploymentStep, SummaryDeploymentStepDisplayDriver<StockLocationsDeploymentStep>>();
        services.AddDeploymentStepSchema<StockLocationsDeploymentStepSchema>();
    }
}

/// <summary>
/// Adds the stock on hand and stock movements reports to Reports > Commerce.
/// </summary>
[RequireFeatures(ReportsConstants.Feature)]
public sealed class ReportsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddReport<StockOnHandReport>();
        services.AddReport<StockMovementsReport>();
    }
}

/// <summary>
/// Lets shoppers ask to hear when a sold-out product is back, and emails them when it is.
/// </summary>
[Feature(InventoryConstants.Features.StockAlerts)]
public sealed class StockAlertsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<StockAlertMigrations>()
            .AddIndexProvider<StockAlertIndexProvider>();
        services.AddScoped<StockAlertService>();
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(StockAlertService.EmailKind, LocalizationSource.Create<StockAlertsStartup>("Back in stock"), LocalizationSource.Create<StockAlertsStartup>("{{ StockItem.Title }} and {{ ProductUrl }}."));
        services.AddScoped<IStockLevelHandler, BackInStockAlertHandler>();
        services.AddScoped<CrestApps.OrchardCore.Customers.PersonalData.ICommercePersonalDataContributor, StockAlertPersonalDataContributor>();
        services.AddContentPart<ProductPart>()
            .UseDisplayDriver<StockAlertDisplayDriver>();
    }
}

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
        services.AddScoped<IPurchaseCurrencyProvider, PurchaseCurrencyProvider>();
        services.AddDisplayDriver<PurchaseOrder, PurchaseOrderDisplayDriver>();
        services.AddDisplayDriver<PurchaseOrderEditViewModel, PurchaseOrderEditDisplayDriver>();
        services.AddNavigationProvider<PurchaseOrdersAdminMenu>();
    }

    public override void Configure(Microsoft.AspNetCore.Builder.IApplicationBuilder app, Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddStockItemSearchEndpoint();
}

[Feature(InventoryConstants.Features.Api)]
public sealed class ApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapInventoryApi();
        routes.MapInventoryAdminApi();
    }
}

/// <summary>
/// Tells webhooks about stock when the Commerce Webhooks feature is on.
/// </summary>
[RequireFeatures(CommerceConstants.Features.Webhooks)]
public sealed class WebhooksStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IStockLevelHandler, StockWebhookHandler>();
        services.AddWebhookEvent(CommerceWebhookEvents.StockChanged, "Stock changed", "Stock");
        services.AddWebhookEvent(CommerceWebhookEvents.StockLow, "Stock running low", "Stock");
        services.AddWebhookEvent(CommerceWebhookEvents.StockSoldOut, "Stock sold out", "Stock");
    }
}
