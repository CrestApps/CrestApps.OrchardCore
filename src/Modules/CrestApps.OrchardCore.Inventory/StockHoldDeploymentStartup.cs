using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Tracking;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Exports the stock held for demands with a deployment step.
/// </summary>
[Feature(InventoryConstants.Features.Requisitions)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class StockHoldDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<StockHoldsDeploymentSource, StockHoldsDeploymentStep, StockHoldsDeploymentStepDisplayDriver>();
}
