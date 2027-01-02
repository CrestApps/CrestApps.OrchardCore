using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Portability;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Exports RMM connections and account mappings with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<RmmConnectionsDeploymentSource, RmmConnectionsDeploymentStep, SummaryDeploymentStepDisplayDriver<RmmConnectionsDeploymentStep>>();
        services.AddDeployment<RmmAccountMappingsDeploymentSource, RmmAccountMappingsDeploymentStep, SummaryDeploymentStepDisplayDriver<RmmAccountMappingsDeploymentStep>>();
    }
}
