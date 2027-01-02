using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// Describes the snapshot event to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddWorkflowActivitySchema<ProfessionalServicesKpiSnapshotTakenEventSchema>();
}
