using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Services;

namespace CrestApps.OrchardCore.Banking.Disbursements.Services;

/// <summary>
/// Stamps a batch with when and by whom its bank file went to the bank, so the batches page says it too.
/// </summary>
internal sealed class DisbursementAchFileObserver : IAchOriginationObserver
{
    private readonly IDisbursementBatchManager _batches;

    public DisbursementAchFileObserver(IDisbursementBatchManager batches)
    {
        _batches = batches;
    }

    public async Task OnFileChangedAsync(AchFileChange change, CancellationToken cancellationToken = default)
    {
        if (change.Kind != AchFileChangeKind.Transmitted
            || change.File.OwnerKind != DisbursementsConstants.AchOwnerKind
            || await _batches.FindByIdAsync(change.File.GroupId, cancellationToken) is not { } batch)
        {
            return;
        }

        batch.DeliveredUtc = change.File.TransmittedUtc;
        batch.DeliveredBy = change.File.TransmittedBy;
        await _batches.UpdateAsync(batch, cancellationToken: cancellationToken);
    }
}
