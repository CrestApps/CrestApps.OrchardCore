using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp;

/// <summary>
/// Exports the Mailchimp settings with a deployment. They name the secret that holds the API key, never the key.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteSettingsPropertyDeploymentStep<MailchimpSettings, DeploymentStartup>(
            S => S["Mailchimp settings"],
            S => S["The Mailchimp settings, with the name of the secret that holds the API key."]);
    }
}
