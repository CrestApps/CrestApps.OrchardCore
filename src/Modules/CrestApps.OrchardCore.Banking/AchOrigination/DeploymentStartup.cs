using CrestApps.OrchardCore.Banking.AchOrigination.Deployments;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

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
        services.AddSiteSettingsPropertyDeploymentStep<AchOriginationSettings, DeploymentStartup>(
            S => S["ACH origination settings"],
            S => S["The limits of the ACH network the site keeps to: the largest same-day entry and the time to apply a notice of change."]);
    }
}
