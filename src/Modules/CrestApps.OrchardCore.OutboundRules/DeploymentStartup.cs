using CrestApps.OrchardCore.OutboundRules.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Exports the site's own limits. The decisions stay on the site, and so do the lawyers' reviews: each site's own
/// administrator states those.
/// </summary>
[Feature(OutboundRulesConstants.FeatureId)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteSettingsPropertyDeploymentStep<OutboundRulesSettings, DeploymentStartup>(
            S => S["Outbound rules settings"],
            S => S["Exports your own calling hours and limits for calls and texts, and the numbers that may be shown. Lawyers' reviews aren't exported."]);
    }
}
