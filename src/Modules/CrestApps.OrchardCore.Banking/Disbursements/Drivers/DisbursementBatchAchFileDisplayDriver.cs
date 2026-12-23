using CrestApps.OrchardCore.Banking.Disbursements.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Banking.Disbursements.Drivers;

/// <summary>
/// Links a batch sent as a bank file to the file's page in ACH files.
/// </summary>
internal sealed class DisbursementBatchAchFileDisplayDriver : DisplayDriver<DisbursementBatch>
{
    public override IDisplayResult Display(DisbursementBatch batch, BuildDisplayContext context)
        => batch.HasFile && batch.Provider == DisbursementsConstants.Providers.Nacha
            ? View("DisbursementBatch_AchFile_SummaryAdmin", batch).Location("ActionsMenu:20")
            : null;
}
