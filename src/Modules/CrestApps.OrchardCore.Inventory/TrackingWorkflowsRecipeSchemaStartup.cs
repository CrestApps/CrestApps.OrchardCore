using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Describes the tracking workflow activities to CrestApps Recipes.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class TrackingWorkflowsRecipeSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TrackedUnitReceivedEventSchema>()
            .AddWorkflowActivitySchema<TrackedUnitUpdatedEventSchema>()
            .AddWorkflowActivitySchema<TrackedUnitIssuedEventSchema>()
            .AddWorkflowActivitySchema<IssueStockTaskSchema>();
}
