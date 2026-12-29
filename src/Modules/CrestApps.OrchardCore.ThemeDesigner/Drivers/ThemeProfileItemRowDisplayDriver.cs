using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The row of an item on the page of a profile. A module that adds a kind can add to the row with a driver of its own.
/// </summary>
internal sealed class ThemeProfileItemRowDisplayDriver : DisplayDriver<ThemeProfileItemRow>
{
    public override Task<IDisplayResult> DisplayAsync(ThemeProfileItemRow row, BuildDisplayContext context)
    {
        context.PrepareRow();

        return CombineAsync(
            View("ThemeProfileItemRow_Checkbox_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("ThemeProfileItemRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeProfileItemRow_Description_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("ThemeProfileItemRow_DefaultTags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:5"),
            View("ThemeProfileItemRow_Status_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:10")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("ThemeProfileItemRow_Buttons_SummaryAdmin", row).Location("Actions:5").RenderWhen(HasActions),
            View("ThemeProfileItemRow_ActionsMenu_SummaryAdmin", row).Location("ActionsMenu:5").RenderWhen(HasActions),
            View("ThemeProfileItemRow_DefaultMeta_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );

        // Without this, a row nobody can act on has a menu with nothing in it.
        Task<bool> HasActions()
            => Task.FromResult(row.CanManage || row.CanTakeOut);
    }
}
