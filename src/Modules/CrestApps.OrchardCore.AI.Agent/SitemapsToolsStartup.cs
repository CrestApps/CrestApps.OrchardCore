using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.Sitemaps;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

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
            .WithTitle(S["List Sitemaps"])
            .WithDescription(S["Lists the sitemaps and sitemap indexes with their path, enabled state and sources (content types with frequency and priority, custom paths), and the cached sitemap files. Use it to see what search engines are given."])
            .WithCategory(S["Search Engine Optimization"])
            .Selectable();

        services.AddCoreAITool<SaveSitemapTool>(SaveSitemapTool.TheName)
            .WithTitle(S["Save Sitemap"])
            .WithDescription(S["Creates a sitemap, or updates a sitemap or a sitemap index: name, path, enabled, and the sources of a sitemap (content type sources and custom path sources). The given source list replaces the existing one; the path must be unique and end in .xml."])
            .WithCategory(S["Search Engine Optimization"])
            .Selectable();

        services.AddCoreAITool<DeleteSitemapTool>(DeleteSitemapTool.TheName)
            .WithTitle(S["Delete Sitemap"])
            .WithDescription(S["Deletes a sitemap or a sitemap index. Indexes that contain the sitemap are not updated."])
            .WithCategory(S["Search Engine Optimization"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<PurgeSitemapCacheTool>(PurgeSitemapCacheTool.TheName)
            .WithTitle(S["Purge Sitemap Cache"])
            .WithDescription(S["Lists the cached sitemap files, or clears one or all of them; they are built again when next asked for."])
            .WithCategory(S["Search Engine Optimization"])
            .AsWrite()
            .Selectable();
    }
}

/// <summary>
/// Registers the sitemap index tool when Sitemaps and Deployment are on (issue 1412, O15): indexes are saved through
/// Orchard Core's Sitemaps deployment and recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Sitemaps, OrchardCoreFeatureIds.Deployment)]
public sealed class SitemapIndexToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SitemapIndexToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SitemapIndexToolsStartup(IStringLocalizer<SitemapIndexToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveSitemapIndexTool>(SaveSitemapIndexTool.TheName)
            .WithTitle(S["Save Sitemap Index"])
            .WithDescription(S["Creates a sitemap index, or changes its name, path, enabled state and which sitemaps it contains."])
            .WithCategory(S["Search Engine Optimization"])
            .AsWrite()
            .Selectable();
    }
}
