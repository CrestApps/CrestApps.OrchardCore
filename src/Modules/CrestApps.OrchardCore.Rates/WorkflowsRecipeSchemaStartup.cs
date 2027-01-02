using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Describes the Rates workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<WorkRoleChangedEventSchema>()
            .AddWorkflowActivitySchema<SetWorkRoleActiveTaskSchema>()
            .AddWorkflowActivitySchema<RateCardChangedEventSchema>()
            .AddWorkflowActivitySchema<SetRateCardStatusTaskSchema>();
    }
}
