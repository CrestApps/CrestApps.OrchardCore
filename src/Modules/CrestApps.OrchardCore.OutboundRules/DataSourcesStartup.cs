using CrestApps.OrchardCore.OutboundRules.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Exposes the decisions about calls and texts as a data source of Orchard Core, for reports and data pipelines.
/// </summary>
[Feature(OutboundRulesConstants.FeatureId)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<OutboundDecisionsReportDataSet>()
            .AddScoped<OutboundOverridesReportDataSet>()
            .AddDataSource<OutboundRulesReportDataSource>();
    }
}
