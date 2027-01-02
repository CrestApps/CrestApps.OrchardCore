using CrestApps.OrchardCore.Banking.EftOrigination.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Imports EFT originators with a recipe step.
/// </summary>
[Feature(EftOriginationConstants.Features.EftOrigination)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<EftOriginatorProfilesRecipeStep>();
    }
}
