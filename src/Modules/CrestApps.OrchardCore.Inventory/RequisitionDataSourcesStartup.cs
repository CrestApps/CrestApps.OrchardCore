using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Adds the purchase requisitions and their lines to the Inventory data source.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class RequisitionDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddScoped<IInventoryReportDataSet, PurchaseRequisitionsReportDataSet>()
            .AddScoped<IInventoryReportDataSet, PurchaseRequisitionLinesReportDataSet>();
}
