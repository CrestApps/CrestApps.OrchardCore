using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Renders an item in the list of the archive.
/// </summary>
internal sealed class MoodleArchiveRowDisplayDriver : DisplayDriver<MoodleArchiveRow>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodleArchiveRow item, BuildDisplayContext context)
    {
        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodleArchiveRow_Fields_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodleArchiveRow_Activity_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Activity:1"),
            View("MoodleArchiveRow_Course_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Course:1"),
            View("MoodleArchiveRow_Written_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Written:1"),
            View("MoodleArchiveRow_Replies_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:10")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Replies:1"));
    }
}
