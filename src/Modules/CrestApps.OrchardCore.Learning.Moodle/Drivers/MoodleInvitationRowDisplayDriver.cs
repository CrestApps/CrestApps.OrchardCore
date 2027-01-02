using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Renders a wave of invitations in the list of a move.
/// </summary>
internal sealed class MoodleInvitationRowDisplayDriver : DisplayDriver<MoodleInvitationRow>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodleInvitationRow row, BuildDisplayContext context)
    {
        if (context.Shape is Shape shape)
        {
            shape.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodleInvitationRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodleInvitationRow_Status_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            View("MoodleInvitationRow_Counts_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Counts:1"),
            View("MoodleInvitationRow_Start_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Start:1"),
            View("MoodleInvitationRow_Buttons_SummaryAdmin", row).RenderWhen(() => Task.FromResult(!row.Wave.IsFinished)).Location("Actions:5"));
    }
}
