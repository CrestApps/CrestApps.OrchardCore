using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// The rows of the ACH files list and the cards of a file's page.
/// </summary>
internal sealed class AchOriginatedFileDisplayDriver : DisplayDriver<AchOriginatedFile>
{
    public override Task<IDisplayResult> DisplayAsync(AchOriginatedFile file, BuildDisplayContext context)
    {
        if (context.DisplayType == OrchardCoreConstants.DisplayType.Detail)
        {
            return CombineAsync(
                View("AchOriginatedFile_Fields_Detail", file).Location(OrchardCoreConstants.DisplayType.Detail, "Content:1"),
                View("AchOriginatedFile_Batches_Detail", file).Location(OrchardCoreConstants.DisplayType.Detail, "Content:20"));
        }

        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("AchOriginatedFile_Fields_SummaryAdmin", file)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "File:1"),
            View("AchOriginatedFile_Tags_SummaryAdmin", file)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("AchOriginatedFile_Description_SummaryAdmin", file)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("AchOriginatedFile_Buttons_SummaryAdmin", file).Location("Actions:5"),
            View("AchOriginatedFile_ActionsMenu_SummaryAdmin", file).Location("ActionsMenu:10"));
    }
}
