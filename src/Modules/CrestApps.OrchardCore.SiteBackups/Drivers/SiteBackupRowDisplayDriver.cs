using CrestApps.OrchardCore.SiteBackups.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.SiteBackups.Drivers;

/// <summary>
/// Shows a backup in the list of a site, in both layouts.
/// </summary>
internal sealed class SiteBackupRowDisplayDriver : DisplayDriver<SiteBackupRow>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(SiteBackupRow row, BuildDisplayContext context)
    {
        if (context.Shape is Shape shape)
        {
            shape.Classes.Add("item");
        }

        return CombineAsync(
            View("SiteBackupRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Taken:1"),
            View("SiteBackupRow_Status_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            View("SiteBackupRow_Size_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Size:1")
                .RenderWhen(() => Task.FromResult(row.Backup.IsComplete)),
            View("SiteBackupRow_Reason_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Reason:1"),
            View("SiteBackupRow_Problems_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Taken:5")
                .RenderWhen(() => Task.FromResult(row.Error is not null || row.Backup.MissingFileCount > 0 || (row.Backup.IsComplete && !row.Backup.HasDataProtectionKeys))),
            View("SiteBackupRow_ActionsMenu_SummaryAdmin", row)
                .Location("ActionsMenu:5")
                .RenderWhen(() => Task.FromResult(!row.Backup.IsOpen)));
    }
}
