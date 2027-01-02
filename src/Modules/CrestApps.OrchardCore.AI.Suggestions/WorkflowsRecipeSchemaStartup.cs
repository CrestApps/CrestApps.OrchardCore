using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Describes the AI suggestion workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AISuggestionCreatedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionAcceptedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionRejectedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionAutoAppliedEventSchema>()
            .AddWorkflowActivitySchema<AISuggestionUndoneEventSchema>()
            .AddWorkflowActivitySchema<RejectAISuggestionTaskSchema>();
    }
}
