using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The lifecycle workflow events and the Retire Knowledge Article task.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class LifecycleWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IKnowledgeArticleLifecycleObserver, KnowledgeArticleWorkflowObserver>());
        services.AddActivity<KnowledgeArticleStateChangedEvent, KnowledgeArticleEventDisplayDriver<KnowledgeArticleStateChangedEvent>>();
        services.AddActivity<KnowledgeArticleReviewDueEvent, KnowledgeArticleEventDisplayDriver<KnowledgeArticleReviewDueEvent>>();
        services.AddActivity<RetireKnowledgeArticleTask, RetireKnowledgeArticleTaskDisplayDriver>();
    }
}
