using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Suppliers;
using CrestApps.OrchardCore.PageSections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Suppliers as accounts (plan M16): the Supplier part on the Account type and its tab, the supplier directory purchase
/// orders and requisitions pick suppliers from, when the Accounts feature is on.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature)]
public sealed class SuppliersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<SupplierPart>()
            .UseDisplayDriver<SupplierPartDisplayDriver>()
            .UseDisplayDriver<SupplierPriceListDisplayDriver>()
            .AddHandler<SupplierPriceListContentHandler>();
        services.AddIndexProvider<SupplierIndexProvider>();
        services.AddDataMigration<SupplierMigrations>();
        services.AddScoped<ISupplierDirectory, SupplierDirectory>();

        // Supplier price lists (plan M16 (6)), edited on the Supplier tab and read when purchase lines are added.
        services.AddSupplierPriceListsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SupplierPriceList>, SupplierPriceListHandler>());
        services.AddIndexProvider<SupplierPriceListIndexProvider>();
        services.AddDataMigration<SupplierPriceListMigrations>();
        services.AddPageSection(AccountPageTabs.PageName, SupplierPartDisplayDriver.Tab, LocalizationSource.Create<SuppliersStartup>("Supplier"), "fa-solid fa-truck-field", AccountPageTabs.GetPosition(SupplierPartDisplayDriver.Tab));
    }
}
