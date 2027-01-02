using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// What the row of a widget shows besides that of any item: its type, its zone and order, its layer, and why no page shows it.
/// </summary>
internal sealed class ThemeWidgetRowDisplayDriver : DisplayDriver<ThemeProfileItemRow>
{
    private readonly ThemeWidgets _widgets;
    private readonly ThemeZones _zones;
    private readonly ThemeLayers _layers;
    private readonly IThemeProfileManager _profileManager;

    // The same for every row of a page.
    private ThemeZoneList _zoneList;

    public ThemeWidgetRowDisplayDriver(
        ThemeWidgets widgets,
        ThemeZones zones,
        ThemeLayers layers,
        IThemeProfileManager profileManager)
    {
        _widgets = widgets;
        _zones = zones;
        _layers = layers;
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
        var zones = _zoneList ??= await _zones.GetZonesAsync((await _profileManager.GetAsync(row.ProfileId))?.Items);
        var model = new ThemeWidgetRowViewModel
        {
            IsReadable = widget is not null,
            WidgetType = type?.DisplayName ?? widget?.ContentItem.ContentType,
            HasType = type is not null,
            Zone = widget?.Zone,
            Position = widget?.Position ?? 0,
            IsZoneShown = widget is null || zones.IsShown(widget.Zone),
            Layer = widget?.Layer,
            HasLayer = await _layers.ExistsAsync(widget?.Layer),
        };

        return Combine(
            View("ThemeWidgetRow_Zone_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:7")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:7"),
            View("ThemeWidgetRow_Tags_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:6")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:6"));
    }
}
