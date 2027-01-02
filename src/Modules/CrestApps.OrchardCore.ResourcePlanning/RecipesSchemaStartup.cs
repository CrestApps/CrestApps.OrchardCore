using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.ResourcePlanning.Deployments;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Describes the Resource Planning recipe and deployment steps and settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, CapacityProfilesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, AllocationsRecipeStepSchema>();
        services.AddDeploymentStepSchema<CapacityProfilesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<AllocationsDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, ResourcePlanningSettingsSchema>();
    }
}
