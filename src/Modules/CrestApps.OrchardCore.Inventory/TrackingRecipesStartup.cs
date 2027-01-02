using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Tracking;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Imports serial numbers and lots with a recipe step.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class TrackingRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<TrackedUnitsRecipeStep>();
}
