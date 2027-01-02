using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Posts the billable time of approved periods: a rate snapshot for every billable-stage entry and a billable item for
/// the minutes its agreement doesn't cover or that go beyond the balance, keyed by the entry, so posting again changes
/// nothing. Work order time is skipped: Work Orders bills its labor.
/// </summary>
public interface ITimeEntryPostingService
{
    /// <summary>
    /// Posts an approved period, or posts it again (a retry, or after a reversal): items not invoiced are made, changed
    /// or withdrawn to match; invoiced items stay, more minutes become a new item, and fewer minutes are recorded as a
    /// credit to issue on the invoice.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was posted, or why it wasn't.</returns>
    Task<TimePostingResult> PostAsync(string approvalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Withdraws the billable items of a period being recalled. Refused, and nothing changes, when one of them is on an
    /// invoice. Rate snapshots are kept.
    /// </summary>
    /// <param name="approval">The approval being recalled.</param>
    /// <param name="entries">The period's time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it was refused, or <see langword="null"/>.</returns>
    Task<string> WithdrawAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default);
}
