using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Describes the stock hold workflow events to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class StockHoldWorkflowsRecipeSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<StockHeldEventSchema>()
            .AddWorkflowActivitySchema<StockHoldReleasedEventSchema>();
}
