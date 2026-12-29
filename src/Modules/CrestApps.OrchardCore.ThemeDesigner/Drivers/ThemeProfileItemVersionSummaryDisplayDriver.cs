using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The row of a version in the history of an item.
/// </summary>
internal sealed class ThemeProfileItemVersionSummaryDisplayDriver : DisplayDriver<ThemeProfileItemVersionSummary>
{
    public override Task<IDisplayResult> DisplayAsync(ThemeProfileItemVersionSummary version, BuildDisplayContext context)
    {
        context.PrepareRow();

        return CombineAsync(
            View("ThemeProfileItemVersionSummary_Fields_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeProfileItemVersionSummary_DefaultTags_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "What:5"),
            View("ThemeProfileItemVersionSummary_DefaultMeta_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "By:5"),
            View("ThemeProfileItemVersionSummary_Buttons_SummaryAdmin", version).Location("Actions:5")
        );
    }
}
