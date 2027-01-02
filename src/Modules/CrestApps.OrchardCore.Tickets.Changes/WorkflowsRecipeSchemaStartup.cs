using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Changes.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// Describes the change workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<ChangeSubmittedEventSchema>()
            .AddWorkflowActivitySchema<ChangeApprovedEventSchema>()
            .AddWorkflowActivitySchema<ChangeRejectedEventSchema>()
            .AddWorkflowActivitySchema<ChangeImplementedEventSchema>()
            .AddWorkflowActivitySchema<ChangeBackedOutEventSchema>()
            .AddWorkflowActivitySchema<ChangeStateChangedEventSchema>()
            .AddWorkflowActivitySchema<MoveChangeTaskSchema>();
}
