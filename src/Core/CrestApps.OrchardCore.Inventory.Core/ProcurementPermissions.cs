using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Inventory.Core;

/// <summary>
/// The permissions of purchase requisitions. They live beside the requisition services, whose access rule reads them.
/// </summary>
public static class ProcurementPermissions
{
    /// <summary>
    /// Sees, changes and orders every purchase requisition, and delivers what arrived for them.
    /// </summary>
    public static readonly Permission ManageRequisitions = new(
        "ManageRequisitions",
        LocalizationSource.Create("Manage purchase requisitions", typeof(ProcurementPermissions)));

    /// <summary>
    /// Asks for stock to be bought, and sees one's own purchase requisitions.
    /// </summary>
    public static readonly Permission RequestPurchases = new(
        "RequestPurchases",
        LocalizationSource.Create("Request purchases", typeof(ProcurementPermissions)),
        [ManageRequisitions]);
}
