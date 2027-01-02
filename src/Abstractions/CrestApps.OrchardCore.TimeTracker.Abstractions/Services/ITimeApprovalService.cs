using System.Security.Claims;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// The approval of people's time per period (feature Time Approval): submitting a period locks its time and asks its
/// approvers through Approvals; approving it posts its billable time; recalling it gives it back; an approved entry is
/// corrected by a reversal. Every command runs under a lock per person and reads the period as it is stored inside it, so
/// two decisions at once leave one result.
/// </summary>
public interface ITimeApprovalService
{
    /// <summary>
    /// Finds the period a day of a person's time belongs to: their pay period when they have a pay schedule, else the
    /// week from Monday to Sunday in their time zone.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="date">A day, in the person's time zone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The period.</returns>
    Task<TimeApprovalWindow> GetPeriodAsync(string userId, DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the approval of a person's period, without making one.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="periodStart">The first day of the period.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or <see langword="null"/> when the period was never submitted.</returns>
    Task<TimeApproval> FindAsync(string userId, DateOnly periodStart, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an approval by its id.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or <see langword="null"/>.</returns>
    Task<TimeApproval> FindByIdAsync(string approvalId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits the period a day belongs to: checks its time (nothing running, no day over 24 hours), locks it and asks
    /// its approvers.
    /// </summary>
    /// <param name="userId">The person whose time it is.</param>
    /// <param name="date">A day of the period, in the person's time zone.</param>
    /// <param name="actor">Who submits it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or why it was refused.</returns>
    Task<TimeApprovalResult> SubmitAsync(string userId, DateOnly date, ClaimsPrincipal actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a submitted or approved period back to open: a pending request is withdrawn, the billable items of an
    /// approved period are withdrawn (its rate snapshots are kept) and its time unlocks. Refused once one of its items is
    /// on an invoice, and when the caller saw a submitted period that was approved since.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <param name="actor">Who recalls it.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or why it was refused.</returns>
    Task<TimeApprovalResult> RecallAsync(string approvalId, string actor, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a submitted period directly and posts its billable time, without deciding its approval request. People
    /// decide a period in Approvals, and the period follows its request when it closes; nothing in the product calls this.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <param name="actor">Who approved it.</param>
    /// <param name="note">The approver's note.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or why it was refused.</returns>
    Task<TimeApprovalResult> ApproveAsync(string approvalId, string actor, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a submitted period back to its person directly: its time unlocks. Like <see cref="ApproveAsync"/>, it doesn't
    /// decide the approval request.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <param name="actor">Who sent it back.</param>
    /// <param name="note">Why.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or why it was refused.</returns>
    Task<TimeApprovalResult> RejectAsync(string approvalId, string actor, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves a person's period because the same period was approved elsewhere, such as their Workforce timesheet:
    /// the period's time is locked and approved in one step. While a submitted period that overlaps it waits for its
    /// approval request, nothing is approved and the request's approvers decide
    /// (<see cref="TimeApprovalErrors.RequestPending"/>, with that period), so no stage of its policy is skipped. Time that
    /// an approval of another span holds stays with it. One approval per person and period.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="periodStart">The first day of the period approved elsewhere.</param>
    /// <param name="periodEnd">The last day of the period approved elsewhere.</param>
    /// <param name="source">What approved it, one of <see cref="TimeApprovalSources"/>.</param>
    /// <param name="actor">Who approved it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The approval, or why it was refused.</returns>
    Task<TimeApprovalResult> ApprovePeriodAsync(string userId, DateOnly periodStart, DateOnly periodEnd, string source, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Corrects an entry of an approved period: the change is kept with the entry and in the approval's history, and the
    /// entry's billing follows (an item not invoiced yet is changed; an invoiced one stays and the difference becomes a
    /// new item). Rate snapshots are kept.
    /// </summary>
    /// <param name="reversal">The entry, what it becomes and why.</param>
    /// <param name="actor">Who corrects it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry, or why it was refused.</returns>
    Task<TimeTrackerResult> ReverseAsync(TimeEntryReversal reversal, ClaimsPrincipal actor, CancellationToken cancellationToken = default);
}
