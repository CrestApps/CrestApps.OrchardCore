using CrestApps.Core.Support;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The rules of widgets: someone needs the same permissions for the widget's content type as they would to write and
/// publish such content anywhere else. A widget whose type or layer is gone is kept, and shows again when that is back.
/// </summary>
internal sealed class ThemeWidgetHandler : ThemeProfileItemHandlerBase
{
    private readonly ThemeWidgets _widgets;
    private readonly ThemeZones _zones;
    private readonly ThemeLayers _layers;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public ThemeWidgetHandler(
        ThemeWidgets widgets,
        ThemeZones zones,
        ThemeLayers layers,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        ILogger<ThemeWidgetHandler> logger,
        IStringLocalizer<ThemeWidgetHandler> stringLocalizer)
    {
        _widgets = widgets;
        _zones = zones;
        _layers = layers;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task ListingAsync(ThemeProfileListingContext context, CancellationToken cancellationToken = default)
    {
        var rows = context.Rows.Where(row => row.Item.Kind == ThemeProfileItemKinds.Widget).ToArray();

        if (rows.Length == 0)
        {
            return;
        }

        // As a page shows them: by zone, then by their order in it. Those nobody can place come last.
        var zones = (await _zones.GetZonesAsync(context.Profile.Items)).Names;
        var places = zones.Select((zone, index) => (zone, index)).ToDictionary(entry => entry.zone, entry => entry.index, StringComparer.OrdinalIgnoreCase);
        var ordered = rows
            .Select(row => (Row: row, Widget: row.Item.Hidden ? null : _widgets.Read(row.Item)))
            .OrderBy(entry => entry.Widget?.Zone is null)
            .ThenBy(entry => places.GetValueOrDefault(entry.Widget?.Zone ?? string.Empty, int.MaxValue))
            .ThenBy(entry => entry.Widget?.Zone, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Widget?.Position)
            .ThenBy(entry => entry.Row.Item.Name, StringComparer.OrdinalIgnoreCase);
        var order = 0;

        foreach (var (row, _) in ordered)
        {
            row.Order = order++;
        }
    }

    /// <inheritdoc />
    public override async Task ChangingAsync(ThemeProfileChangingContext context, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> zones = null;

        foreach (var item in context.Changed.Where(item => item.Kind == ThemeProfileItemKinds.Widget && !item.Hidden))
        {
            if (string.IsNullOrWhiteSpace(item.Name))
            {
                context.Errors.Add(S["Enter a name for the widget."]);
            }

            if (_widgets.Read(item) is not { } widget)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(widget.Zone))
            {
                context.Errors.Add(S["Choose the zone '{0}' goes in.", item.Name]);
            }
            else
            {
                // A layout finds its zones by their exact name.
                zones ??= (await _zones.GetZonesAsync(context.After.Items)).Names;

                var typed = widget.Zone.Trim();
                var zone = zones.FirstOrDefault(name => string.Equals(name, typed, StringComparison.OrdinalIgnoreCase)) ?? typed;

                if (zone != widget.Zone)
                {
                    widget.Zone = zone;
                    _widgets.Write(item, widget);
                }
            }

            if (string.IsNullOrWhiteSpace(widget.Layer))
            {
                context.Errors.Add(S["Choose the layer '{0}' is in.", item.Name]);
            }
            else if (!await _layers.ExistsAsync(widget.Layer))
            {
                CheckMissingLayer(context, item, widget.Layer);
            }
        }

        if (!context.ChecksPermissions)
        {
            return;
        }

        await CheckAsync(
            context.Changed,
            CommonPermissions.EditContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to change '{0}', because you may not edit content of the type '{1}'.", name, type]));
        await CheckAsync(
            GetRemoved(context.Before, context.After),
            CommonPermissions.EditContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to take out '{0}', because you may not edit content of the type '{1}'.", name, type]));
    }

    /// <inheritdoc />
    public override Task DeletingAsync(ThemeProfileChangingContext context, CancellationToken cancellationToken = default)
        => !context.ChecksPermissions ? Task.CompletedTask : CheckAsync(
            context.Before.Items,
            CommonPermissions.EditContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to delete '{0}', because you may not edit content of the type '{1}'.", name, type]));

    /// <inheritdoc />
    public override async Task PublishingAsync(ThemeProfilePublishingContext context, CancellationToken cancellationToken = default)
    {
        await WarnAboutMissingLayersAsync(context);
        await WarnAboutZonesAsync(context);

        if (!context.ChecksPermissions)
        {
            return;
        }

        await CheckAsync(
            context.After.Items.Where(item => context.Before.FindById(item.ItemId)?.GetFingerprint() != item.GetFingerprint()),
            CommonPermissions.PublishContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to publish '{0}', because you may not publish content of the type '{1}'.", name, type]));

        // Visitors stop seeing these, which takes the same permission as unpublishing content.
        await CheckAsync(
            GetRemoved(context.Before, context.After),
            CommonPermissions.PublishContent,
            (name, type) => context.Errors.Add(S["You aren't allowed to take '{0}' off the site, because you may not publish content of the type '{1}'.", name, type]));
    }

    // The profile can still be published, but whoever does it would think that everyone sees these widgets.
    private async Task WarnAboutMissingLayersAsync(ThemeProfilePublishingContext context)
    {
        var layers = (await _layers.GetNamesAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = context.After.Items
            .Where(item => item.Kind == ThemeProfileItemKinds.Widget && !item.Hidden)
            .Select(item => (item.Name, _widgets.Read(item)?.Layer))
            .Where(widget => !string.IsNullOrEmpty(widget.Layer) && !layers.Contains(widget.Layer))
            .GroupBy(widget => widget.Layer, widget => widget.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var layer in missing)
        {
            context.Warnings.Add(S["The site doesn't have the layer '{0}', so no page shows these widgets in it: {1}. Add the layer on the 'Layers' page, or choose another one for them.", layer.Key, string.Join(", ", layer)]);
        }
    }

    // The same for a zone the layout doesn't show.
    private async Task WarnAboutZonesAsync(ThemeProfilePublishingContext context)
    {
        var zones = await _zones.GetZonesAsync(context.After.Items);
        var notShown = _widgets.List(context.After)
            .Where(entry => !string.IsNullOrEmpty(entry.Widget.Zone) && !zones.IsShown(entry.Widget.Zone))
            .GroupBy(entry => entry.Widget.Zone, entry => entry.Item.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var zone in notShown)
        {
            var names = string.Join(", ", zone);

            context.Warnings.Add(zone.Key.Equals(StarterDesignFooter.Zone, StringComparison.OrdinalIgnoreCase) && StarterDesignFooter.LeavesOutWidgets(context.StarterDesign)
                ? S["The starter design has a footer of its own, so no page shows these widgets in the zone '{0}': {1}. To show them in it, open 'Change design' on the profile's page and turn on 'Show the widgets in the Footer zone'. Or choose another zone for them.", zone.Key, names]
                : S["The layout of the profile doesn't show the zone '{0}', so no page shows these widgets in it: {1}. Choose another zone for them.", zone.Key, names]);
        }
    }

    // Only someone who puts a widget in a layer can choose another one. One that was in it before, or is taken back from an
    // earlier version, stays as it is and shows again when the layer is back.
    private void CheckMissingLayer(ThemeProfileChangingContext context, ThemeProfileItem item, string layer)
    {
        if (context.Source == ThemeProfileItemVersionSource.Imported)
        {
            _logger.LogWarning("The widget '{Name}' is in the layer '{Layer}', which the site doesn't have, so no page shows it.", item.Name.SanitizeLogValue(), layer.SanitizeLogValue());
        }
        else if (context.Source == ThemeProfileItemVersionSource.Saved &&
            !string.Equals(context.Before.FindById(item.ItemId) is { } before ? _widgets.Read(before)?.Layer : null, layer, StringComparison.OrdinalIgnoreCase))
        {
            context.Errors.Add(S["'{0}' is in the layer '{1}', which the site doesn't have. Add it on the 'Layers' page first, or choose another one.", item.Name, layer]);
        }
    }

    private static IEnumerable<ThemeProfileItem> GetRemoved(ThemeProfileContent before, ThemeProfileContent after)
        => before.Items.Where(item => after.FindById(item.ItemId) is null);

    private async Task CheckAsync(IEnumerable<ThemeProfileItem> items, Permission permission, Action<string, string> refuse)
    {
        foreach (var item in items.Where(item => item.Kind == ThemeProfileItemKinds.Widget && !item.Hidden))
        {
            if (_widgets.Read(item) is { } widget &&
                await _widgets.GetTypeAsync(widget.ContentItem.ContentType) is { } type &&
                !await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, permission, widget.ContentItem))
            {
                refuse(item.Name, type.DisplayName);
            }
        }
    }
}
