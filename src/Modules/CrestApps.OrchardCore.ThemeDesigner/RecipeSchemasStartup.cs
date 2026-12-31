using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.ThemeDesigner.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Describes the recipe and deployment steps to CrestApps Recipes, so the recipe editor and the AI can validate them.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AppearanceProfilesRecipeStepSchema>();
        services.AddDeploymentStepSchema<AppearanceProfilesDeploymentStepSchema>();
    }
}
