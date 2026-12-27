using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Exports EFT originators with a deployment step.
/// </summary>
[Feature(DisbursementsConstants.Features.EftDirectDeposit)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<EftOriginatorProfilesDeploymentSource, EftOriginatorProfilesDeploymentStep>();
    }
}
