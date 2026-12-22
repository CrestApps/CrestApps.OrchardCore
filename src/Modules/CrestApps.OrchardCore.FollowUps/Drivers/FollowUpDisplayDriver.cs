using CrestApps.OrchardCore.FollowUps.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.FollowUps.Drivers;

/// <summary>
/// A row of the follow-ups list, in the List and the Grid layouts.
/// </summary>
public sealed class FollowUpDisplayDriver : DisplayDriver<FollowUp>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(FollowUp followUp, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("FollowUp_Fields_SummaryAdmin", followUp)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Record:1"),
            View("FollowUp_Description_SummaryAdmin", followUp)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("FollowUp_Tags_SummaryAdmin", followUp)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "State:5"),
            View("FollowUp_Buttons_SummaryAdmin", followUp).Location("Actions:5"));
    }
}
