using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// A row of the change list and of the standard change template list, in both layouts.
/// </summary>
internal sealed class ChangeRowDisplayDriver : DisplayDriver<ChangeRow>
{
    public override IDisplayResult Display(ChangeRow row, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape shape)
        {
            shape.Classes.Add("item");
        }

        return Combine(
            View("ChangeRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ChangeRow_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ChangeRow_Buttons_SummaryAdmin", row).Location("Actions:5"));
    }
}
