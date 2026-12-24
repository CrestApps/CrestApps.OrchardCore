using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Sitemaps;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Sitemaps;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that list, save and delete sitemaps, when the Sitemaps feature is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Sitemaps)]
public sealed class SitemapsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SitemapsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SitemapsToolsStartup(IStringLocalizer<SitemapsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListSitemapsTool>(ListSitemapsTool.TheName)
            .WithTitle(S["List sitemaps"])
            .WithDescription(S["Lists the sitemaps and sitemap indexes with their path, enabled state and sources (content types with frequency and priority, custom paths), and the cached sitemap files. Use it to see what search engines are given."])
            .WithCategory(S["Search engine optimization"])
            .AsRead()
            .RequirePermission(SitemapsPermissions.ManageSitemaps)
            .Selectable();

        services.AddCoreAITool<SaveSitemapTool>(SaveSitemapTool.TheName)
            .WithTitle(S["Save sitemap"])
            .WithDescription(S["Creates a sitemap, or updates a sitemap or a sitemap index: name, path, enabled, and the sources of a sitemap (content type sources and custom path sources). The given source list replaces the existing one; the path must be unique and end in .xml."])
            .WithCategory(S["Search engine optimization"])
            .AsWrite()
            .RequirePermission(SitemapsPermissions.ManageSitemaps)
            .Selectable();

        services.AddCoreAITool<DeleteSitemapTool>(DeleteSitemapTool.TheName)
            .WithTitle(S["Delete sitemap"])
            .WithDescription(S["Deletes a sitemap or a sitemap index. Indexes that contain the sitemap are not updated."])
            .WithCategory(S["Search engine optimization"])
            .AsDestructive()
            .RequirePermission(SitemapsPermissions.ManageSitemaps)
            .Selectable();
    }
}
