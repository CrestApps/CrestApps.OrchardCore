using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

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
