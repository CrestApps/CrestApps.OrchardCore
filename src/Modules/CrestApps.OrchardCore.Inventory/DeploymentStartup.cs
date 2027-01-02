using CrestApps.OrchardCore.Inventory.Deployments;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<StockDeploymentSource, StockDeploymentStep, StockDeploymentStepDisplayDriver>();
        services.AddDeployment<StockLocationsDeploymentSource, StockLocationsDeploymentStep, SummaryDeploymentStepDisplayDriver<StockLocationsDeploymentStep>>();
        services.AddDeploymentStepSchema<StockLocationsDeploymentStepSchema>();
    }
}
