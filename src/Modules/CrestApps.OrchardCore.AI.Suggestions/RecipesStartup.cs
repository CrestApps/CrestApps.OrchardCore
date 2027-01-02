using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Portability;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.AI.Suggestions;

/// <summary>
/// Imports AI suggestions with a recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<AISuggestionsRecipeStep>();
}
