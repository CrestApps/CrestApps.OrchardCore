using CrestApps.OrchardCore.KnowledgeBase.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The knowledge articles data set of the Knowledge Base data source.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class LifecycleDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IKnowledgeBaseReportDataSet, KnowledgeArticlesReportDataSet>();
}
