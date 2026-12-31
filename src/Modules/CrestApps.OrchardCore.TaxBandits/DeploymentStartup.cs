using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.TaxBandits;

/// <summary>
/// Exports the TaxBandits settings with a deployment. A key entered on the page stays encrypted for this tenant; one kept
/// in Orchard Core's secrets is only named.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteSettingsPropertyDeploymentStep<TaxBanditsSettings, DeploymentStartup>(
            S => S["TaxBandits settings"],
            S => S["The client IDs of the TaxBandits account and the names of the secrets that hold its keys."]);
    }
}
