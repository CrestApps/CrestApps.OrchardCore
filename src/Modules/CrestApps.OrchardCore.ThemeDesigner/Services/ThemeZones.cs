using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Finds the zones widgets can go in. Orchard Core has no list of them: a zone is a name a layout renders. They are read
/// from the layout the site renders with, the profile's own one first, and from the list of zones an administrator keeps
/// for Layers, when there is one.
/// </summary>
internal sealed partial class ThemeZones
{
    // A theme renders the page's meta tags in it, inside the head.
    private const string HeadZone = "HeadMeta";

    private readonly IThemeShapeExplorer _shapeExplorer;
    private readonly ThemeSiteItems _siteItems;
    private readonly ISiteService _siteService;

    public ThemeZones(
        IThemeShapeExplorer shapeExplorer,
        ThemeSiteItems siteItems,
        ISiteService siteService)
    {
        _shapeExplorer = shapeExplorer;
        _siteItems = siteItems;
        _siteService = siteService;
    }

    /// <summary>
    /// Lists the zones, or returns an empty list when the layout can't be read.
    /// </summary>
    /// <param name="items">The items of the profile.</param>
    public async Task<IReadOnlyList<string>> ListAsync(IEnumerable<ThemeProfileItem> items)
    {
        var profile = new ThemeProfileContent(items);
        var site = await _siteItems.GetAsync();
        var layout = profile.FindTemplate(ThemeDesignScope.Site, "Layout")?.Content ??
            site.FindTemplate(ThemeDesignScope.Site, "Layout")?.Content ??
            (await _shapeExplorer.GetShapeSourceAsync(ThemeDesignScope.Site, "Layout"))?.Content;

        // Pages of a certain kind can have a layout of their own.
        var alternates = profile.Items
            .Concat(site.Items)
            .Where(item => item.Kind == ThemeProfileItemKinds.SiteTemplate && item.Name.StartsWith("Layout__", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Content);

        var zones = alternates.Prepend(layout).SelectMany(Find).ToList();

        if (zones.Count == 0)
        {
            return [];
        }

        var settings = await _siteService.GetSiteSettingsAsync();

        if (settings.Properties["LayerSettings"]?["Zones"] is JsonArray layerZones)
        {
            zones.AddRange(layerZones.OfType<JsonValue>().Select(zone => zone.ToString()));
        }

        // Every layout renders the page's content in this one.
        return zones
            .Append("Content")
            .Where(zone => !string.IsNullOrWhiteSpace(zone) && !zone.Equals(HeadZone, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Finds the zones a layout renders, written in Liquid or Razor.
    /// </summary>
    /// <param name="layout">The source of the layout.</param>
    internal static IEnumerable<string> Find(string layout)
        => string.IsNullOrEmpty(layout)
            ? []
            : ZoneRegex().Matches(layout).Select(match => match.Groups["zone"].Value);

    [GeneratedRegex("""(?:\bRenderSection(?:Async)?\(\s*(?:name:\s*)?|\{%-?\s*render_section\s+(?:name:\s*)?)["'](?<zone>[A-Za-z0-9_]+)["']""", RegexOptions.None, 1000)]
    private static partial Regex ZoneRegex();
}
