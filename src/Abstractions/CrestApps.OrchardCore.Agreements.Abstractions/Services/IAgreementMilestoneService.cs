using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Moves the milestones of agreements on: billable once the work is done, billed once it is invoiced. A milestone only
/// moves forward, unless what billed it is gone or the work it was due on isn't done after all, and moving it isn't an
/// amendment of the agreement.
/// </summary>
public interface IAgreementMilestoneService
{
    /// <summary>
    /// Moves a milestone to a state. One already in that state, or past it, is left as it is. A milestone that becomes
    /// billable is told to the observers (<see cref="IAgreementObserver.OnMilestoneBillableAsync"/>), once it is saved.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="milestoneId">The milestone.</param>
    /// <param name="status">The state.</param>
    /// <param name="billableItemId">The record that bills it, such as an invoice, or <see langword="null"/> to keep the one it has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreement, or why it couldn't be changed.</returns>
    Task<AgreementCommandResult> MarkAsync(string agreementId, string milestoneId, MilestoneStatus status, string billableItemId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a billed milestone billable again, because the record that billed it is gone or no longer asks for it. One that
    /// isn't billed, or is billed by another record, is left as it is. The observers aren't told: whoever bills it calls this.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="milestoneId">The milestone.</param>
    /// <param name="billableItemId">The record that billed it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreement, or why it couldn't be changed.</returns>
    Task<AgreementCommandResult> ReleaseAsync(string agreementId, string milestoneId, string billableItemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a billable milestone pending again, because the work it was due on isn't done after all. One that is billed
    /// already stays billed: what billed it is corrected instead. The observers aren't told.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="milestoneId">The milestone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreement, or why it couldn't be changed.</returns>
    Task<AgreementCommandResult> ReopenAsync(string agreementId, string milestoneId, CancellationToken cancellationToken = default);
}
