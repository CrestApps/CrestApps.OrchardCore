using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Software;
using OrchardCore.Deployment;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Exports software licenses with a deployment step.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class SoftwareDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<SoftwareLicensesDeploymentSource, SoftwareLicensesDeploymentStep, SoftwareLicensesDeploymentStepDisplayDriver>();
}
