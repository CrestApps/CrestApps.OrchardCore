using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Renders a record in the list of a run.
/// </summary>
internal sealed class MoodleRecordRowDisplayDriver : DisplayDriver<MoodleRecordRow>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodleRecordRow record, BuildDisplayContext context)
    {
        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodleRecordRow_Fields_SummaryAdmin", record)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodleRecordRow_Outcome_SummaryAdmin", record)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Outcome:1"),
            View("MoodleRecordRow_Kind_SummaryAdmin", record)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Kind:1"),
            View("MoodleRecordRow_Course_SummaryAdmin", record)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Course:1"),
            View("MoodleRecordRow_Reason_SummaryAdmin", record)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Reason:1"));
    }
}
