using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.ResourcePlanning.Deployments;
using CrestApps.OrchardCore.Workforce;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// Exports capacity profiles with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<CapacityProfilesDeploymentSource, CapacityProfilesDeploymentStep, SummaryDeploymentStepDisplayDriver<CapacityProfilesDeploymentStep>>();
        services.AddDeployment<AllocationsDeploymentSource, AllocationsDeploymentStep, SummaryDeploymentStepDisplayDriver<AllocationsDeploymentStep>>();
    }
}
