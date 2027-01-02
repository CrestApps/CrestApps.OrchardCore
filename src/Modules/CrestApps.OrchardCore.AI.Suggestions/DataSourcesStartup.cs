using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Exposes AI suggestions as the AI Suggestions data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<AISuggestionsReportDataSource>()
            .AddScoped<IAISuggestionsReportDataSet, AISuggestionsDataSet>();
    }
}
