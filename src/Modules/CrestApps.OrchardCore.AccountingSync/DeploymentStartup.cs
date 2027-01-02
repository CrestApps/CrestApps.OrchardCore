using CrestApps.OrchardCore.AccountingSync.Deployments;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync;

[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AccountingMappingsDeploymentSource, AccountingMappingsDeploymentStep, SummaryDeploymentStepDisplayDriver<AccountingMappingsDeploymentStep>>();
    }
}
