using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <content>
/// The agreement's milestones: marked billable or billed, released and reopened.
/// </content>
internal sealed partial class AgreementCommandService
{
    /// <inheritdoc/>
    public Task<AgreementCommandResult> MarkAsync(string agreementId, string milestoneId, MilestoneStatus status, string billableItemId = null, CancellationToken cancellationToken = default)
        => RunOnMilestoneAsync(agreementId, milestoneId, async (agreement, milestone) =>
        {
            if (milestone.Status >= status)
            {
                return;
            }

            milestone.Status = status;
            milestone.BillableItemId = billableItemId ?? milestone.BillableItemId;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);

            if (status == MilestoneStatus.Billable)
            {
                await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.MilestoneBillable, AgreementId = agreement.ItemId, RelatedId = milestone.Id }, cancellationToken);
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<AgreementCommandResult> ReleaseAsync(string agreementId, string milestoneId, string billableItemId, CancellationToken cancellationToken = default)
        => RunOnMilestoneAsync(agreementId, milestoneId, async (agreement, milestone) =>
        {
            if (milestone.Status != MilestoneStatus.Billed || !string.Equals(milestone.BillableItemId, billableItemId, StringComparison.Ordinal))
            {
                return;
            }

            milestone.Status = MilestoneStatus.Billable;
            milestone.BillableItemId = null;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<AgreementCommandResult> ReopenAsync(string agreementId, string milestoneId, CancellationToken cancellationToken = default)
        => RunOnMilestoneAsync(agreementId, milestoneId, async (agreement, milestone) =>
        {
            if (milestone.Status != MilestoneStatus.Billable)
            {
                return;
            }

            milestone.Status = MilestoneStatus.Pending;
            milestone.BillableItemId = null;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }, cancellationToken);

    // Runs a change of one milestone as a command on its agreement.
    private Task<AgreementCommandResult> RunOnMilestoneAsync(string agreementId, string milestoneId, Func<Agreement, AgreementMilestone, Task> change, CancellationToken cancellationToken)
        => RunAsync(agreementId, async (agreement, result) =>
        {
            if (agreement.Milestones?.Find(milestone => string.Equals(milestone.Id, milestoneId, StringComparison.Ordinal)) is not { } milestone)
            {
                result.Fail("The agreement has no such milestone.");

                return;
            }

            await change(agreement, milestone);
        }, cancellationToken);
}
