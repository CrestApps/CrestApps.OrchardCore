using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// What the row of a widget shows besides that of any item: its type, its zone, when it shows, and why no page shows it.
/// </summary>
internal sealed class ThemeWidgetRowDisplayDriver : DisplayDriver<ThemeProfileItemRow>
{
    private readonly ThemeWidgets _widgets;
    private readonly ThemeZones _zones;
    private readonly IThemeProfileManager _profileManager;

    private Task<IReadOnlyList<string>> _layoutZones;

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
        var zones = await (_layoutZones ??= ListZonesAsync(row.ProfileId));
        var model = new ThemeWidgetRowViewModel
        {
            ProfileId = row.ProfileId,
            ItemId = row.Item.ItemId,
            IsReadable = widget is not null,
            WidgetType = type?.DisplayName ?? widget?.ContentItem.ContentType,
            HasType = type is not null,
            Zone = widget?.Zone,
            HasZone = widget is null || zones.Count == 0 || zones.Contains(widget.Zone, StringComparer.OrdinalIgnoreCase),
            ConditionCount = widget?.Rule?.Conditions.Count ?? 0,
            CanManage = row.CanManage,
        };

        return Combine(
            View("ThemeWidgetRow_Tags_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:6")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:6"),
            View("ThemeWidgetRow_ActionsMenu_SummaryAdmin", model).Location("ActionsMenu:3"));
    }

    private async Task<IReadOnlyList<string>> ListZonesAsync(string profileId)
        => await _zones.ListAsync((await _profileManager.GetAsync(profileId))?.Items);
}
