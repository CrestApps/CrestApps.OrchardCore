using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Adds the serial numbers and lots to the Inventory data source.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class TrackingDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IInventoryReportDataSet, TrackedUnitsReportDataSet>();
}
