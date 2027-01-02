using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Tickets.Changes.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// Exposes the changes as the Changes data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddDataSource<ChangesReportDataSource>()
            .AddScoped<IChangesReportDataSet, ChangesDataSet>();
}
