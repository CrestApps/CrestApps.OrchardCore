using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Renders a run in the list of a move.
/// </summary>
internal sealed class MoodleRunRowDisplayDriver : DisplayDriver<MoodleRunRow>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodleRunRow run, BuildDisplayContext context)
    {
        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodleRunRow_Fields_SummaryAdmin", run)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodleRunRow_Status_SummaryAdmin", run)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            View("MoodleRunRow_Outcomes_SummaryAdmin", run)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Outcomes:1"),
            View("MoodleRunRow_Started_SummaryAdmin", run)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Started:1"),
            View("MoodleRunRow_Buttons_SummaryAdmin", run).Location("Actions:5"));
    }
}
