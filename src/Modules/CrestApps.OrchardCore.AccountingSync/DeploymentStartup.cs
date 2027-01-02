using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Deployments;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.DataConnectors;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AccountingSync;

[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AccountingMappingsDeploymentSource, AccountingMappingsDeploymentStep, SummaryDeploymentStepDisplayDriver<AccountingMappingsDeploymentStep>>();
    }
}
