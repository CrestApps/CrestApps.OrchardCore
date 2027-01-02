using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Exposes rate cards and work roles as the Rates data source, for reports and data pipelines. It holds bill rates only.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<RatesReportDataSource>()
            .AddScoped<IRatesReportDataSet, RateCardRegisterDataSet>()
            .AddScoped<IRatesReportDataSet, WorkRolesDataSet>();
    }
}
