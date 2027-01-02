using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The row of a published version of a profile.
/// </summary>
internal sealed class ThemeProfileVersionSummaryDisplayDriver : DisplayDriver<ThemeProfileVersionSummary>
{
    public override Task<IDisplayResult> DisplayAsync(ThemeProfileVersionSummary version, BuildDisplayContext context)
    {
        context.PrepareRow();

        return CombineAsync(
            View("ThemeProfileVersionSummary_Fields_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeProfileVersionSummary_DefaultTags_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "What:5"),
            View("ThemeProfileVersionSummary_DefaultMeta_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "By:5"),
            View("ThemeProfileVersionSummary_Buttons_SummaryAdmin", version).Location("Actions:5")
        );
    }
}
