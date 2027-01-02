using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Tracking;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Exports serial numbers and lots with a deployment step.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TrackingDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TrackedUnitsDeploymentSource, TrackedUnitsDeploymentStep, TrackedUnitsDeploymentStepDisplayDriver>();
}
