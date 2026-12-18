using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Providers;

/// <summary>
/// Writes a page's <c>BreadcrumbList</c> from its URL: the home page, then each page whose path the page's path starts
/// with (<c>/blog</c> for <c>/blog/my-post</c>), then the page. A segment that is no page of its own is skipped. It is
/// registered only when Orchard Core's Autoroute feature is enabled.
/// </summary>
internal sealed class BreadcrumbStructuredDataProvider : IStructuredDataProvider
{
    /// <summary>
    /// The most levels a trail has; deeper paths are rare and the lookups add up.
    /// </summary>
    internal const int MaxLevels = 8;

    private readonly ISiteService _siteService;
    private readonly IAutorouteEntries _autorouteEntries;
    private readonly IContentManager _contentManager;
    private readonly ContentItemUrlResolver _urlResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="BreadcrumbStructuredDataProvider"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="autorouteEntries">The Autoroute entries, which map paths to content items.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="urlResolver">The resolver of content item URLs.</param>
    public BreadcrumbStructuredDataProvider(
        ISiteService siteService,
        IAutorouteEntries autorouteEntries,
        IContentManager contentManager,
        ContentItemUrlResolver urlResolver)
    {
        _siteService = siteService;
        _autorouteEntries = autorouteEntries;
        _contentManager = contentManager;
        _urlResolver = urlResolver;
    }

    /// <inheritdoc/>
    public int Order => StructuredDataProviderOrder.Site + 10;

    /// <inheritdoc/>
    public async Task BuildAsync(StructuredDataContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Purpose != StructuredDataPurpose.Page || context.ContentItem is null)
        {
            return;
        }

        var settings = await _siteService.GetSettingsAsync<StructuredDataSettings>();

        if (!settings.IncludeBreadcrumbs)
        {
            return;
        }

        var (found, entry) = await _autorouteEntries.TryGetEntryByContentItemIdAsync(context.ContentItem.ContentItemId);

        if (!found || !string.IsNullOrEmpty(entry.JsonPath) || string.IsNullOrEmpty(entry.Path))
        {
            return;
        }

        var site = await _siteService.GetSiteSettingsAsync();
        var items = new List<(string Name, string Url)>
        {
            (site.SiteName, $"{context.BaseUrl}/"),
        };

        foreach (var parentPath in GetParentPaths(entry.Path))
        {
            var (parentFound, parent) = await _autorouteEntries.TryGetEntryByPathAsync(parentPath);

            if (!parentFound || !string.IsNullOrEmpty(parent.JsonPath))
            {
                continue;
            }

            var parentItem = await _contentManager.GetAsync(parent.ContentItemId, VersionOptions.Published);

            if (parentItem is null || string.IsNullOrWhiteSpace(parentItem.DisplayText))
            {
                continue;
            }

            items.Add((parentItem.DisplayText, ContentItemUrlResolver.ToAbsoluteUrl(context.BaseUrl, await _urlResolver.GetPathAsync(parentItem))));
        }

        // The URL is known only when the item's type is described; every page has breadcrumbs.
        var pageUrl = string.IsNullOrEmpty(context.Url)
            ? await _urlResolver.GetUrlAsync(context.ContentItem)
            : context.Url;

        items.Add((context.ContentItem.DisplayText, pageUrl));

        var list = Build(items, pageUrl);

        if (list is not null)
        {
            context.Graph.Add(list);
        }
    }

    /// <summary>
    /// Lists the paths a path starts with, shortest first: <c>/a/b/c</c> gives <c>/a</c> and <c>/a/b</c>.
    /// </summary>
    /// <param name="path">The path of the page, with or without its leading slash.</param>
    /// <returns>The parent paths, with a leading slash.</returns>
    internal static IEnumerable<string> GetParentPaths(string path)
    {
        var segments = (path ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);

        for (var count = 1; count < segments.Length && count < MaxLevels; count++)
        {
            yield return "/" + string.Join('/', segments, 0, count);
        }
    }

    /// <summary>
    /// Builds the <c>BreadcrumbList</c> node of a trail, or nothing when the trail has fewer than two entries.
    /// </summary>
    /// <param name="items">The entries, home first.</param>
    /// <param name="pageUrl">The URL of the page, which names the node.</param>
    /// <returns>The node, or <see langword="null"/>.</returns>
    internal static JsonObject Build(IReadOnlyList<(string Name, string Url)> items, string pageUrl)
    {
        var entries = items
            .Where(item => !string.IsNullOrWhiteSpace(item.Name) && !string.IsNullOrWhiteSpace(item.Url))
            .DistinctBy(item => item.Url, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (entries.Count < 2 || string.IsNullOrEmpty(pageUrl))
        {
            return null;
        }

        var list = JsonLd.CreateNode("BreadcrumbList", pageUrl + "#breadcrumb");
        var elements = new JsonArray();

        for (var index = 0; index < entries.Count; index++)
        {
            elements.Add(new JsonObject
            {
                [StructuredDataConstants.Keywords.Type] = "ListItem",
                ["position"] = index + 1,
                ["name"] = entries[index].Name.Trim(),
                ["item"] = entries[index].Url,
            });
        }

        list["itemListElement"] = elements;

        return list;
    }
}
