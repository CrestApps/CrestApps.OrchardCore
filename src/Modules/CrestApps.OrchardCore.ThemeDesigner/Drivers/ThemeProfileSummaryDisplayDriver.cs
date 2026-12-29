using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The row of a profile in the list of profiles.
/// </summary>
internal sealed class ThemeProfileSummaryDisplayDriver : DisplayDriver<ThemeProfileSummary>
{
    public override Task<IDisplayResult> DisplayAsync(ThemeProfileSummary profile, BuildDisplayContext context)
    {
        context.PrepareRow();

        return CombineAsync(
            View("ThemeProfileSummary_Fields_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeProfileSummary_Description_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("ThemeProfileSummary_Status_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("ThemeProfileSummary_DefaultTags_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:10")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Items:5"),
            View("ThemeProfileSummary_Buttons_SummaryAdmin", profile).Location("Actions:5"),
            View("ThemeProfileSummary_ActionsMenu_SummaryAdmin", profile).Location("ActionsMenu:5"),
            View("ThemeProfileSummary_DefaultMeta_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }
}
