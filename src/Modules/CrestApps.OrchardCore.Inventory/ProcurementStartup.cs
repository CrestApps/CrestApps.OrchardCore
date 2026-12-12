using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Reports.DataSources;
using CrestApps.OrchardCore.Inventory.Suppliers;
using CrestApps.OrchardCore.PageSections;
using Microsoft.Extensions.DependencyInjection;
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
            .UseDisplayDriver<SupplierPartDisplayDriver>();
        services.AddIndexProvider<SupplierIndexProvider>();
        services.AddDataMigration<SupplierMigrations>();
        services.AddScoped<ISupplierDirectory, SupplierDirectory>();
        services.AddPageSection(AccountPageTabs.PageName, SupplierPartDisplayDriver.Tab, LocalizationSource.Create<SuppliersStartup>("Supplier"), "fa-solid fa-truck-field", AccountPageTabs.GetPosition(SupplierPartDisplayDriver.Tab));
    }
}

/// <summary>
/// Adds the suppliers to the Inventory data source.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class SuppliersDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IInventoryReportDataSet, SuppliersReportDataSet>();
}
