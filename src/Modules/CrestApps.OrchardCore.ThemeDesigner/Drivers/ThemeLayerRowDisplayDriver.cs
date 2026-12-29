using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// What the row of a layer shows besides that of any item: how many conditions it has, and why its widgets never show.
/// </summary>
internal sealed class ThemeLayerRowDisplayDriver : DisplayDriver<ThemeProfileItemRow>
{
    private readonly ThemeLayers _layers;

    public ThemeLayerRowDisplayDriver(ThemeLayers layers)
    {
        _layers = layers;
    }

    public override IDisplayResult Display(ThemeProfileItemRow row, BuildDisplayContext context)
    {
        if (row.Item.Kind != ThemeProfileItemKinds.Layer || row.Item.Hidden || row.Source is null)
        {
            return null;
        }

        return View("ThemeLayerRow_Tags_SummaryAdmin", new ThemeLayerRowViewModel { ConditionCount = _layers.Read(row.Item)?.LayerRule.Conditions.Count })
            .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:6")
            .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:6");
    }
}
