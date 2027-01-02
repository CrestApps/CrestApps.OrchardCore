using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Imports capacity profiles with a recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<CapacityProfilesRecipeStep>();
        services.AddRecipeExecutionStep<AllocationsRecipeStep>();
    }
}
