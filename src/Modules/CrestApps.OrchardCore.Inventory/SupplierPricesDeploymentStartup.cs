using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Suppliers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Exports supplier price lists with a deployment step.
/// </summary>
[Feature(InventoryConstants.Features.PurchaseOrders)]
[RequireFeatures(AccountsConstants.Feature, OrchardCoreFeatureIds.Deployment)]
public sealed class SupplierPricesDeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<SupplierPricesDeploymentSource, SupplierPricesDeploymentStep, SupplierPricesDeploymentStepDisplayDriver>();
}
