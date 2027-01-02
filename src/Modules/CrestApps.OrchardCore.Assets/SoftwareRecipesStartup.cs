using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Software;
using OrchardCore.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Imports software licenses with a recipe step and exports them with a deployment step.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class SoftwareRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<SoftwareLicensesRecipeStep>();
}
