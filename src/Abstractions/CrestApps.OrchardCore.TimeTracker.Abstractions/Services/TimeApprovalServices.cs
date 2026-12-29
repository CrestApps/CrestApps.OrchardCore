using System.Security.Claims;
using CrestApps.OrchardCore.Records;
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

/// <summary>
/// Says which days a person's approval period covers, such as their Payroll pay schedule's pay period. The time approval
/// service asks every provider and takes the first answer; without one, the period is the week from Monday to Sunday in
/// the person's time zone.
/// </summary>
public interface ITimeApprovalPeriodProvider
{
    /// <summary>
    /// Gets the order the provider is asked in; lower first: a person's own period, such as their pay schedule's, comes
    /// before a site's default.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Finds the period a day of a person's time belongs to.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="staffMemberId">The person's staff record, or <see langword="null"/>.</param>
    /// <param name="date">The day, in the person's time zone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The period, or <see langword="null"/> when this provider doesn't know it.</returns>
    Task<TimeApprovalWindow> GetPeriodAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken = default);
}

/// <summary>
/// Names more people who may approve a time approval, beyond the person's manager, such as the project manager of a
/// project task in the period (registered by Projects). Each person named decides every stage of the request.
/// </summary>
public interface ITimeApprovalApproverSource
{
    /// <summary>
    /// Finds the people who may approve the period.
    /// </summary>
    /// <param name="approval">The approval being submitted.</param>
    /// <param name="entries">The period's time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their user ids.</returns>
    Task<IReadOnlyList<string>> GetApproverUserIdsAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default);
}

/// <summary>
/// Hears about time approvals after each change is saved, such as to start workflows.
/// </summary>
public interface ITimeApprovalObserver
{
    /// <summary>
    /// Called after an approval changes.
    /// </summary>
    /// <param name="action">What happened: one of <see cref="TimeApprovalActions"/>.</param>
    /// <param name="approval">The approval as it is now.</param>
    /// <param name="actor">Who did it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(string action, TimeApproval approval, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called after an entry of an approved period is posted: rated, and billed when it has uncovered minutes.
    /// </summary>
    /// <param name="approval">The approval.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="billedMinutes">The minutes billed, 0 when the entry is covered or isn't billable.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnEntryPostedAsync(TimeApproval approval, TimeEntry entry, int billedMinutes, CancellationToken cancellationToken = default);
}

/// <summary>
/// Who may see and act on whose time approvals: everyone's with <c>ViewTimeEntries</c>, else one's own and, with
/// <c>ApproveTime</c>, those of the people one manages. Every list, data set and page of time approvals goes through it.
/// </summary>
public interface ITimeApprovalAccessService
{
    /// <summary>
    /// Gets which approvals a person may see.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope, or <see langword="null"/> when they may see none.</returns>
    Task<TimeApprovalScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may see an approval.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, TimeApproval approval, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may approve, recall or post an approval: they approve time and manage its person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanManageAsync(ClaimsPrincipal user, TimeApproval approval, CancellationToken cancellationToken = default);
}

/// <summary>
/// How much of the time charged to a record (such as an agreement) the record covers, for posting: the kind of cover,
/// the rounding of each entry, the customer billed and the covered minutes of each entry.
/// </summary>
public sealed class TimeChargeCoverage
{
    /// <summary>
    /// Gets or sets the kind of cover.
    /// </summary>
    public TimeCoverageKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the minutes each entry is rounded up to a multiple of before it counts: 0, 6, 15 or 30.
    /// </summary>
    public int RoundingMinutes { get; set; }

    /// <summary>
    /// Gets or sets the covered minutes of each entry, after rounding, by entry id, for <see cref="TimeCoverageKind.Hours"/>;
    /// an entry it doesn't name is covered for none of its minutes.
    /// </summary>
    public IReadOnlyDictionary<string, int> CoveredMinutes { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the customer the uncovered minutes are billed to, such as the agreement's account.
    /// </summary>
    public RecordRef Party { get; set; }

    /// <summary>
    /// Gets or sets the customer's name, or <see langword="null"/> when the record doesn't know it: it is looked up then.
    /// </summary>
    public string PartyName { get; set; }
}

/// <summary>
/// The kind of cover a record gives the time charged to it.
/// </summary>
public enum TimeCoverageKind
{
    /// <summary>
    /// No time is covered, such as a time-and-materials agreement: every billable minute is billed.
    /// </summary>
    None,

    /// <summary>
    /// An hours balance covers time in start order; minutes beyond it are billed.
    /// </summary>
    Hours,

    /// <summary>
    /// All time is covered, with no balance.
    /// </summary>
    Unlimited,
}

/// <summary>
/// Says how much of the time charged to a kind of record it covers, such as Agreements for <c>Agreement</c>. Posting asks
/// the provider of an entry's <see cref="TimeEntry.ChargedTo"/> kind; time charged to a kind without one is billed in
/// full.
/// </summary>
public interface ITimeChargeCoverageProvider
{
    /// <summary>
    /// Gets the record kind it covers, such as <c>Agreement</c>.
    /// </summary>
    string RecordKind { get; }

    /// <summary>
    /// Finds the cover of the billable entries of a period charged to one record.
    /// </summary>
    /// <param name="chargedTo">The record.</param>
    /// <param name="entries">The billable entries charged to it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cover, or <see langword="null"/> when the record doesn't exist.</returns>
    Task<TimeChargeCoverage> GetCoverageAsync(RecordRef chargedTo, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default);
}

/// <summary>
/// Says which customer time logged on a record is billed to when it is charged to nothing, such as a ticket's account.
/// </summary>
public interface ITimeEntryPartyResolver
{
    /// <summary>
    /// Finds the customer of an entry.
    /// </summary>
    /// <param name="entry">The entry, with its source and source ref.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The customer, as a record such as <c>Account:{id}</c>, or an empty reference.</returns>
    Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>
/// Says whether the record time is logged on lets that time be billed, such as a ticket marked no charge or not
/// billable. Posting asks every rule about each billable-stage entry; time any rule refuses is neither rated, counted
/// against an agreement's cover nor billed. Register one with <c>services.AddTimeEntryBillingRule&lt;T&gt;()</c>.
/// </summary>
public interface ITimeEntryBillingRule
{
    /// <summary>
    /// Gets whether an entry may be billed.
    /// </summary>
    /// <param name="entry">The entry, with its source and source ref.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the record it is logged on is not billed; otherwise
    /// <see langword="true"/>, also for an entry this rule doesn't know.</returns>
    Task<bool> IsBillableAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}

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

/// <summary>
/// What posting a period did.
/// </summary>
public sealed class TimePostingResult
{
    /// <summary>
    /// Gets or sets the minutes billed, by entry: only the entries with billed minutes.
    /// </summary>
    public IReadOnlyDictionary<string, int> BilledMinutes { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the entries rated, by entry: the bill rate of their snapshot.
    /// </summary>
    public IReadOnlyDictionary<string, decimal> BillRates { get; set; } = new Dictionary<string, decimal>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets why posting failed, one of <see cref="TimeApprovalErrors"/> or a posting error, or
    /// <see langword="null"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets what went wrong, for people.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether posting succeeded.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
