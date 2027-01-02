using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The row of an item of a published version.
/// </summary>
internal sealed class ThemeProfileVersionItemDisplayDriver : DisplayDriver<ThemeProfileVersionItem>
{
    public override Task<IDisplayResult> DisplayAsync(ThemeProfileVersionItem item, BuildDisplayContext context)
    {
        context.PrepareRow();

        return CombineAsync(
            View("ThemeProfileVersionItem_Fields_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeProfileVersionItem_DefaultTags_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:5"),
            View("ThemeProfileVersionItem_Status_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:10")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("ThemeProfileVersionItem_Buttons_SummaryAdmin", item).Location("Actions:5")
        );
    }
}
