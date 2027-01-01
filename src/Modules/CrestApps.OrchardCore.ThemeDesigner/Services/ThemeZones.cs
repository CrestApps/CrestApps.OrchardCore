using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Layers.Models;
using OrchardCore.Layers.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Finds the zones widgets can go in, and changes the site's list of them. A zone is a name a layout renders, so they are
/// read from the layout the site renders with, the profile's own one first, besides the list Orchard Core keeps for the
/// widgets of its layers.
/// </summary>
internal sealed partial class ThemeZones : IThemeZones
{
    // A theme renders the page's meta tags in it, inside the head.
    private const string HeadZone = "HeadMeta";

    // Every layout renders the page's content in this one.
    private const string ContentZone = "Content";

    private readonly IThemeShapeExplorer _shapeExplorer;
    private readonly ThemeSiteItems _siteItems;
    private readonly ThemeProfileStore _store;
    private readonly ThemeWidgets _widgets;
    private readonly ISiteService _siteService;
    private readonly ILayerService _layerService;

    internal readonly IStringLocalizer S;

    public ThemeZones(
        IThemeShapeExplorer shapeExplorer,
        ThemeSiteItems siteItems,
        ThemeProfileStore store,
        ThemeWidgets widgets,
        ISiteService siteService,
        ILayerService layerService,
        IStringLocalizer<ThemeZones> stringLocalizer)
    {
        _shapeExplorer = shapeExplorer;
        _siteItems = siteItems;
        _store = store;
        _widgets = widgets;
        _siteService = siteService;
        _layerService = layerService;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetSiteListAsync(CancellationToken cancellationToken = default)
        => (await _siteService.GetSettingsAsync<LayerSettings>()).Zones ?? [];

    /// <summary>
    /// Lists the zones of a profile, in the order of the site's list, each written as the layout does, which finds a zone by
    /// its exact name. A zone one of its widgets is in is always there, so no widget is out of sight.
    /// </summary>
    /// <param name="items">The items of the profile.</param>
    public async Task<ThemeZoneList> GetZonesAsync(IEnumerable<ThemeProfileItem> items)
    {
        var profile = new ThemeProfileContent(items);
        var sources = await ReadLayoutsAsync(profile);
        var layout = FindZones(sources);
        var known = (await GetSiteListAsync())
            .Select(zone => layout.FirstOrDefault(name => string.Equals(name, zone, StringComparison.OrdinalIgnoreCase)) ?? zone)
            .Concat(layout.Append(ContentZone).Order(StringComparer.OrdinalIgnoreCase))
            .Where(zone => !string.IsNullOrWhiteSpace(zone))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var added = GetUsed(profile).Except(known, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();

        string[] names = [.. known, .. added];

        // The site's list is for every theme, so the layout of this profile may not show all of it. One that can't be read, or
        // leaves parts of the page to other files, may show any.
        return new ThemeZoneList(names, layout.Length == 0 || !sources.Where(source => source is not null).All(ThemeLayoutZones.IsComplete)
            ? []
            : names.Where(zone => !zone.Equals(ContentZone, StringComparison.OrdinalIgnoreCase) && !sources.Any(source => ThemeLayoutZones.IsNamedIn(source, zone))).ToArray());
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> SaveSiteListAsync(IEnumerable<string> zones, CancellationToken cancellationToken = default)
    {
        var after = zones.Where(zone => !string.IsNullOrWhiteSpace(zone)).Select(zone => zone.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var removed = (await GetSiteListAsync(cancellationToken)).Except(after, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (removed.Count > 0)
        {
            var published = await _store.GetPublishedAsync(cancellationToken);
            var errors = (await _store.ListAsync(cancellationToken))
                .SelectMany(profile => GetUsed(new ThemeProfileContent(profile.Items)).Select(zone => (Zone: zone, profile.Name)))
                .Concat(GetUsed(published.Content).Select(zone => (Zone: zone, Name: published.ProfileName)))
                .Where(use => removed.Contains(use.Zone))
                .Distinct()
                .GroupBy(use => use.Zone, StringComparer.OrdinalIgnoreCase)
                .Select(zone => S["'{0}' has to stay, because widgets of these profiles are in it: {1}. Move them to another zone first.", zone.Key, string.Join(", ", zone.Select(use => use.Name))].Value)
                .Concat((await _layerService.GetLayerWidgetsMetadataAsync(index => index.Latest || index.Published))
                    .Select(widget => widget.Zone)
                    .Where(zone => zone is not null && removed.Contains(zone))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(zone => S["'{0}' has to stay, because some of the site's own widgets are in it. Move them to another zone and publish them first.", zone].Value))
                .ToArray();

            if (errors.Length > 0)
            {
                return errors;
            }
        }

        var site = await _siteService.LoadSiteSettingsAsync();

        site.Put(new LayerSettings { Zones = after });
        await _siteService.UpdateSiteSettingsAsync(site);

        return [];
    }

    /// <summary>
    /// Finds the zones a layout renders, written in Liquid or Razor.
    /// </summary>
    /// <param name="layout">The source of the layout.</param>
    internal static IEnumerable<string> Find(string layout)
        => string.IsNullOrEmpty(layout)
            ? []
            : ZoneRegex().Matches(layout).Select(match => match.Groups["zone"].Value);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> FindInLayoutAsync(ThemeProfileContent profile, CancellationToken cancellationToken = default)
        => FindZones(await ReadLayoutsAsync(profile, cancellationToken));

    private static string[] FindZones(IEnumerable<string> layouts)
        => layouts
            .SelectMany(Find)
            .Where(zone => !zone.Equals(HeadZone, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private async Task<string[]> ReadLayoutsAsync(ThemeProfileContent profile, CancellationToken cancellationToken = default)
    {
        var site = await _siteItems.GetAsync(cancellationToken);
        var layout = profile.FindTemplate(ThemeDesignScope.Site, "Layout")?.Content ??
            site.FindTemplate(ThemeDesignScope.Site, "Layout")?.Content ??
            (await _shapeExplorer.GetShapeSourceAsync(ThemeDesignScope.Site, "Layout", cancellationToken))?.Content;

        // Pages of a certain kind can have a layout of their own.
        return profile.Items
            .Concat(site.Items)
            .Where(item => item.Kind == ThemeProfileItemKinds.SiteTemplate && item.Name.StartsWith("Layout__", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Content)
            .Prepend(layout)
            .ToArray();
    }

    private IEnumerable<string> GetUsed(ThemeProfileContent profile)
        => _widgets.List(profile).Select(entry => entry.Widget.Zone).Distinct(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex("""(?:\bRenderSection(?:Async)?\(\s*(?:name:\s*)?|\{%-?\s*render_section\s+(?:name:\s*)?)["'](?<zone>[A-Za-z0-9_]+)["']""", RegexOptions.None, 1000)]
    private static partial Regex ZoneRegex();
}
