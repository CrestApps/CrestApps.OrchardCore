using CrestApps.OrchardCore.Plaid.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Plaid;

/// <summary>
/// Exports the Plaid settings with a deployment. They name the secret that holds the Plaid key, never the key.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteSettingsPropertyDeploymentStep<PlaidSettings, DeploymentStartup>(
            S => S["Plaid settings"],
            S => S["The Plaid environment, the client id and the name of the secret that holds the Plaid key."]);
    }
}
