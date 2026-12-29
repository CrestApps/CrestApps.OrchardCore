using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The row of a layer in the list of layers.
/// </summary>
internal sealed class ThemeLayerDisplayDriver : DisplayDriver<ThemeLayer>
{
    public override Task<IDisplayResult> DisplayAsync(ThemeLayer layer, BuildDisplayContext context)
    {
        context.PrepareRow();

        return CombineAsync(
            View("ThemeLayer_Fields_SummaryAdmin", layer)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeLayer_Description_SummaryAdmin", layer)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("ThemeLayer_Conditions_SummaryAdmin", layer)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Conditions:5"),
            View("ThemeLayer_Uses_SummaryAdmin", layer)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:10")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Uses:5"),
            View("ThemeLayer_Buttons_SummaryAdmin", layer).Location("Actions:5"),
            View("ThemeLayer_ActionsMenu_SummaryAdmin", layer).Location("ActionsMenu:5")
        );
    }
}
