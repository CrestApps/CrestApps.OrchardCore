using CrestApps.OrchardCore.ContentAccessControl.Sitemaps;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Sitemaps.Builders;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Leaves restricted content items out of the sitemaps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Sitemaps)]
public sealed class SitemapsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISitemapContentItemExtendedMetadataProvider, RestrictedContentSitemapFilter>();
    }
}
