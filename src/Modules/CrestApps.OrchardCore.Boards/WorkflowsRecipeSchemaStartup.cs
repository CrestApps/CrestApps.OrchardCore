using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// Describes the Boards workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<BoardCreatedEventSchema>()
            .AddWorkflowActivitySchema<BoardUpdatedEventSchema>()
            .AddWorkflowActivitySchema<BoardDeletedEventSchema>()
            .AddWorkflowActivitySchema<BoardCardMovedEventSchema>()
            .AddWorkflowActivitySchema<MoveBoardCardTaskSchema>();
}
