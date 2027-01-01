using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Renders a course backup in the list of a move.
/// </summary>
internal sealed class MoodleFileRowDisplayDriver : DisplayDriver<MoodleFileRow>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodleFileRow file, BuildDisplayContext context)
    {
        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodleFileRow_Fields_SummaryAdmin", file)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodleFileRow_File_SummaryAdmin", file)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("MoodleFileRow_People_SummaryAdmin", file)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "People:1"),
            View("MoodleFileRow_Taken_SummaryAdmin", file)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Taken:1"),
            View("MoodleFileRow_Buttons_SummaryAdmin", file).Location("Actions:5"));
    }
}
