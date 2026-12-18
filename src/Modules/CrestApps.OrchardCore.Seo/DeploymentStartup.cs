using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Seo;

/// <summary>
/// Exports the Advanced SEO site settings with deployment steps; Orchard Core's <c>Settings</c> recipe step
/// imports them.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteSettingsPropertyDeploymentStep<StructuredDataSettings, DeploymentStartup>(
            S => S["Structured data settings"],
            S => S["The site's Schema.org structured data: whether it is rendered, the publisher, its profiles, and the WebSite and search action entries."]);

        services.AddSiteSettingsPropertyDeploymentStep<LlmsTxtSettings, DeploymentStartup>(
            S => S["llms.txt settings"],
            S => S["The llms.txt and llms-full.txt files and the Markdown versions of pages offered to AI agents."]);

        services.AddSiteSettingsPropertyDeploymentStep<AICrawlerSettings, DeploymentStartup>(
            S => S["AI crawler settings"],
            S => S["What robots.txt tells the crawlers of AI companies."]);

        services.AddSiteSettingsPropertyDeploymentStep<SeoAuditSettings, DeploymentStartup>(
            S => S["SEO audit settings"],
            S => S["When pages are audited for search engines and AI answers, and the thresholds of the checks."]);

        services.AddSiteSettingsPropertyDeploymentStep<IndexNowSettings, DeploymentStartup>(
            S => S["IndexNow settings"],
            S => S["Whether changed pages are sent to the IndexNow search engines, with the key and the endpoint."]);
    }
}
