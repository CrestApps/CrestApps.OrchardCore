using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The schemas of the lifecycle workflow activities.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class LifecycleWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<KnowledgeArticleStateChangedEventSchema>()
            .AddWorkflowActivitySchema<KnowledgeArticleReviewDueEventSchema>()
            .AddWorkflowActivitySchema<RetireKnowledgeArticleTaskSchema>();
}
