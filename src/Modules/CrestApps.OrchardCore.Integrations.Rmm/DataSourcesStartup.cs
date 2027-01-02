using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Integrations.Rmm.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Exposes RMM alerts and devices as the RMM data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<RmmReportDataSource>()
            .AddScoped<IRmmReportDataSet, RmmAlertsDataSet>()
            .AddScoped<IRmmReportDataSet, RmmDevicesDataSet>();
    }
}
