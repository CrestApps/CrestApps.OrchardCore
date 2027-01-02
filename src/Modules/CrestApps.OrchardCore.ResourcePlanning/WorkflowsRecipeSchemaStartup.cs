using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.ResourcePlanning.Workflows;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Describes the Resource Planning workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<CapacityProfileChangedEventSchema>()
            .AddWorkflowActivitySchema<SetCapacityContractTaskSchema>()
            .AddWorkflowActivitySchema<AllocationBookedEventSchema>()
            .AddWorkflowActivitySchema<AllocationChangedEventSchema>()
            .AddWorkflowActivitySchema<AllocationReleasedEventSchema>()
            .AddWorkflowActivitySchema<AllocationDeletedEventSchema>()
            .AddWorkflowActivitySchema<OverallocationDetectedEventSchema>()
            .AddWorkflowActivitySchema<BookAllocationTaskSchema>()
            .AddWorkflowActivitySchema<MoveAllocationTaskSchema>()
            .AddWorkflowActivitySchema<ConfirmAllocationTaskSchema>()
            .AddWorkflowActivitySchema<ReleaseAllocationTaskSchema>();
    }
}
