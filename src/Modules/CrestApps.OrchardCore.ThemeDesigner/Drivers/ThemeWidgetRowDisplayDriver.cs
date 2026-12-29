using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// What the row of a widget shows besides that of any item: its type, its zone, its layer, and why no page shows it.
/// </summary>
internal sealed class ThemeWidgetRowDisplayDriver : DisplayDriver<ThemeProfileItemRow>
{
    private readonly ThemeWidgets _widgets;
    private readonly ThemeZones _zones;
    private readonly IThemeProfileManager _profileManager;

    // The same for every row of a page.
    private (ThemeProfileContent Content, ThemeZoneList Zones)? _profile;

    public ThemeWidgetRowDisplayDriver(
        ThemeWidgets widgets,
        ThemeZones zones,
        IThemeProfileManager profileManager)
    {
        _widgets = widgets;
        _zones = zones;
        _profileManager = profileManager;
    }

    public override async Task<IDisplayResult> DisplayAsync(ThemeProfileItemRow row, BuildDisplayContext context)
    {
        if (row.Item.Kind != ThemeProfileItemKinds.Widget || row.Item.Hidden || row.Source is null)
        {
            return null;
        }

        var widget = _widgets.Read(row.Item);
        var type = widget is null ? null : await _widgets.GetTypeAsync(widget.ContentItem.ContentType);
        var (content, zones) = _profile ??= await LoadAsync(row.ProfileId);
        var model = new ThemeWidgetRowViewModel
        {
            IsReadable = widget is not null,
            WidgetType = type?.DisplayName ?? widget?.ContentItem.ContentType,
            HasType = type is not null,
            Zone = widget?.Zone,
            HasZone = widget is null || !zones.IsUnknown(widget.Zone),
            Layer = widget?.Layer,
            HasLayer = content.Find(ThemeProfileItemKinds.Layer, widget?.Layer) is { Hidden: false },
        };

        return Combine(
            View("ThemeWidgetRow_Zone_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:7")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:7"),
            View("ThemeWidgetRow_Tags_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:6")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:6"));
    }

    private async Task<(ThemeProfileContent Content, ThemeZoneList Zones)> LoadAsync(string profileId)
    {
        var items = (await _profileManager.GetAsync(profileId))?.Items;

        return (new ThemeProfileContent(items), await _zones.ListAsync(items));
    }
}
