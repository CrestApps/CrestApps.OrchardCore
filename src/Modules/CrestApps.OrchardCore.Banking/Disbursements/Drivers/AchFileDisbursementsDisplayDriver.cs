using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Banking.Disbursements.Drivers;

/// <summary>
/// Links an ACH file made from a disbursement batch back to the batch's disbursements.
/// </summary>
internal sealed class AchFileDisbursementsDisplayDriver : DisplayDriver<AchOriginatedFile>
{
    public override IDisplayResult Display(AchOriginatedFile file, BuildDisplayContext context)
        => file.OwnerKind == DisbursementsConstants.AchOwnerKind && !string.IsNullOrEmpty(file.GroupId)
            ? View("AchOriginatedFile_Disbursements_Detail", file).Location(OrchardCoreConstants.DisplayType.Detail, "Content:10")
            : null;
}
