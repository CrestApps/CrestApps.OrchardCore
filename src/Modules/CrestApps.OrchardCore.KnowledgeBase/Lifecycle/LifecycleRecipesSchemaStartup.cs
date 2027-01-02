using CrestApps.OrchardCore.KnowledgeBase.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Describes the lifecycle and governance parts to CrestApps Recipes.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class LifecycleRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddScoped<IContentSchemaDefinition, KnowledgeArticleLifecyclePartSchemaDefinition>()
            .AddScoped<IContentSchemaDefinition, KnowledgeCategoryGovernancePartSchemaDefinition>();
}
