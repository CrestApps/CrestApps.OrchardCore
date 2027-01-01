using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Renders a move in the list of moves.
/// </summary>
internal sealed class MoodleSourceDisplayDriver : DisplayDriver<MoodleSource>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodleSource source, BuildDisplayContext context)
    {
        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodleSource_Fields_SummaryAdmin", source)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodleSource_Courses_SummaryAdmin", source)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Courses:1"),
            View("MoodleSource_Release_SummaryAdmin", source)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Release:1"),
            View("MoodleSource_Modified_SummaryAdmin", source)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:1"),
            View("MoodleSource_Buttons_SummaryAdmin", source).Location("Actions:5"));
    }
}
