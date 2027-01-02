using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Describes the serial number recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TrackingRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TrackedUnitsRecipeStepSchema>();
        services.AddDeploymentStepSchema<TrackedUnitsDeploymentStepSchema>();
    }
}
