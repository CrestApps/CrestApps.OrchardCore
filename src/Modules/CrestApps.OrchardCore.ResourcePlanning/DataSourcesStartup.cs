using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Exposes the allocations and people's capacity by day as the Resource Planning data source, for reports and data
/// pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<ResourcePlanningReportDataSource>()
            .AddScoped<IResourcePlanningReportDataSet, AllocationsDataSet>()
            .AddScoped<IResourcePlanningReportDataSet, CapacityDaysDataSet>();
    }
}
