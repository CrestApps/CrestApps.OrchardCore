using CrestApps.OrchardCore.Rates.Deployments;
using CrestApps.OrchardCore.Rates.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Describes the Rates recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, WorkRolesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, RateCardsRecipeStepSchema>();
        services.AddDeploymentStepSchema<WorkRolesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<RateCardsDeploymentStepSchema>();
    }
}
