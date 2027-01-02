using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Moodle.Drivers;

/// <summary>
/// Shows a package in the list of its move.
/// </summary>
internal sealed class MoodlePackageRowDisplayDriver : DisplayDriver<MoodlePackageRow>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(MoodlePackageRow package, BuildDisplayContext context)
    {
        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
        }

        return CombineAsync(
            View("MoodlePackageRow_Fields_SummaryAdmin", package)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MoodlePackageRow_Id_SummaryAdmin", package)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("MoodlePackageRow_Files_SummaryAdmin", package)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Files:1"),
            View("MoodlePackageRow_Courses_SummaryAdmin", package)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Courses:1"),
            View("MoodlePackageRow_Buttons_SummaryAdmin", package).Location("Actions:5"));
    }
}
