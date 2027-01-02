using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.SiteResources.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteResources;

/// <summary>
/// Describes the SiteResources recipe and deployment steps to CrestApps Recipes, so the recipe editor and the AI can validate them.
/// </summary>
[Feature(SiteResourcesConstants.Features.Core)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, SiteResourcesRecipeStepSchema>();
        services.AddDeploymentStepSchema<SiteResourcesDeploymentStepSchema>();
    }
}
