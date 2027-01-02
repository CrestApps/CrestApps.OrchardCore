using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Shows a difference between Moodle and the site in a list.
/// </summary>
internal sealed class MoodleDifferenceRowDisplayDriver : DisplayDriver<MoodleDifferenceRow>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodleDifferenceRow difference, BuildDisplayContext context)
    {
        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodleDifferenceRow_Checkbox_SummaryAdmin", difference)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("MoodleDifferenceRow_Fields_SummaryAdmin", difference)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodleDifferenceRow_Kind_SummaryAdmin", difference)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Kind:1"),
            View("MoodleDifferenceRow_Course_SummaryAdmin", difference)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Course:1"),
            View("MoodleDifferenceRow_Found_SummaryAdmin", difference)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Found:1"),
            View("MoodleDifferenceRow_Accepted_SummaryAdmin", difference)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Found:5"));
    }
}
