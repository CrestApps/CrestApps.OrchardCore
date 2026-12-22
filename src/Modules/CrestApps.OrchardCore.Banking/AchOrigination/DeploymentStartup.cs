using CrestApps.OrchardCore.Banking.AchOrigination.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Exports ACH originators with a deployment step.
/// </summary>
[Feature(AchOriginationConstants.Features.AchOrigination)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AchOriginatorProfilesDeploymentSource, AchOriginatorProfilesDeploymentStep>();
    }
}
