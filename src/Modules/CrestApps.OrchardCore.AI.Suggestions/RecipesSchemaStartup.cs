using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Portability;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Describes the AI suggestions recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AISuggestionsRecipeStepSchema>();
        services.AddDeploymentStepSchema<AISuggestionsDeploymentStepSchema>();
    }
}
