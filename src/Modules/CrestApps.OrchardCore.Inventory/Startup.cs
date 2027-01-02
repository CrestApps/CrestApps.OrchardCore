using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Drivers;
using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Models;
using CrestApps.OrchardCore.Inventory.Navigation;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Inventory;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();
        services.AddAdminLists();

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
