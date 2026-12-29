using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Where a time approval is. Open and Rejected periods can be changed and submitted; Submitted, Approved and Posted
/// periods are locked.
/// </summary>
public enum TimeApprovalStatus
{
    /// <summary>
    /// The period is open: its time can be changed and it can be submitted.
    /// </summary>
    Open,

    /// <summary>
    /// The period is submitted and waits for its approvers.
    /// </summary>
    Submitted,

    /// <summary>
    /// The period is approved; its billable time is not posted yet (or posting failed and is retried).
    /// </summary>
    Approved,

    /// <summary>
    /// An approver sent the period back: it can be changed and submitted again.
    /// </summary>
    Rejected,

    /// <summary>
    /// The period is approved and its billable time is posted: rate snapshots taken and billable items made.
    /// </summary>
    Posted,
}

/// <summary>
/// The approval of one person's time for one period: the person's pay period when they have a pay schedule, else the
/// week from Monday to Sunday in their time zone. There is one per person and period; the entries of a submitted,
/// approved or posted period are locked.
/// </summary>
public sealed class TimeApproval : CatalogItem
{
    /// <summary>
    /// Gets or sets the person whose time it is.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's name, kept for lists.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the person's staff record, when they have one.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period, in the person's time zone.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period, in the person's time zone.
    /// </summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the time zone the period's days are counted in.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets when the period starts, in UTC: the start of <see cref="PeriodStart"/> in <see cref="TimeZoneId"/>.
    /// </summary>
    public DateTime PeriodStartUtc { get; set; }

    /// <summary>
    /// Gets or sets when the period ends, in UTC: the start of the day after <see cref="PeriodEnd"/>.
    /// </summary>
    public DateTime PeriodEndUtc { get; set; }

    /// <summary>
    /// Gets or sets where it is.
    /// </summary>
    public TimeApprovalStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the Approvals request of the last submission.
    /// </summary>
    public string ApprovalRequestId { get; set; }

    /// <summary>
    /// Gets or sets the minutes of the period's time when it was last submitted.
    /// </summary>
    public int TotalMinutes { get; set; }

    /// <summary>
    /// Gets or sets the minutes of billable-stage time when it was last submitted.
    /// </summary>
    public int BillableMinutes { get; set; }

    /// <summary>
    /// Gets or sets the entries another approval held when it was last submitted. They are no part of this period, also
    /// when that approval lets go of them while this one is locked.
    /// </summary>
    public List<string> LeftOutEntryIds { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was last submitted, in UTC.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets who last submitted it.
    /// </summary>
    public string SubmittedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was last approved or sent back, in UTC.
    /// </summary>
    public DateTime? DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets who last approved it or sent it back.
    /// </summary>
    public string DecidedBy { get; set; }

    /// <summary>
    /// Gets or sets the approver's note, such as why it was sent back.
    /// </summary>
    public string DecisionNote { get; set; }

    /// <summary>
    /// Gets or sets how it was approved: <see cref="TimeApprovalSources.Approvals"/> or
    /// <see cref="TimeApprovalSources.Timesheet"/>.
    /// </summary>
    public string ApprovedThrough { get; set; }

    /// <summary>
    /// Gets or sets when its billable time was posted, in UTC.
    /// </summary>
    public DateTime? PostedUtc { get; set; }

    /// <summary>
    /// Gets or sets why the last posting failed; it is retried while the period stays approved.
    /// </summary>
    public string PostingError { get; set; }

    /// <summary>
    /// Gets or sets what happened to it, oldest first.
    /// </summary>
    public List<TimeApprovalChange> History { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether the period's time is locked.
    /// </summary>
    public bool IsLocked
        => Status is TimeApprovalStatus.Submitted or TimeApprovalStatus.Approved or TimeApprovalStatus.Posted;

    /// <summary>
    /// Gets whether the period can be changed and submitted.
    /// </summary>
    public bool IsEditable
        => Status is TimeApprovalStatus.Open or TimeApprovalStatus.Rejected;
}

/// <summary>
/// Something that happened to a time approval.
/// </summary>
public sealed class TimeApprovalChange
{
    /// <summary>
    /// Gets or sets when, in UTC.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who.
    /// </summary>
    public string By { get; set; }

    /// <summary>
    /// Gets or sets what: one of <see cref="TimeApprovalActions"/>.
    /// </summary>
    public string Action { get; set; }

    /// <summary>
    /// Gets or sets a note, such as the reason of a recall.
    /// </summary>
    public string Note { get; set; }
}

/// <summary>
/// What happens to a time approval, kept in its history and told to observers.
/// </summary>
public static class TimeApprovalActions
{
    /// <summary>The period was submitted.</summary>
    public const string Submitted = "Submitted";

    /// <summary>The submission or the approval was taken back.</summary>
    public const string Recalled = "Recalled";

    /// <summary>The period was approved.</summary>
    public const string Approved = "Approved";

    /// <summary>The period was sent back.</summary>
    public const string Rejected = "Rejected";

    /// <summary>The period's billable time was posted.</summary>
    public const string Posted = "Posted";

    /// <summary>An approved entry was corrected by a reversal.</summary>
    public const string Reversed = "Reversed";
}

/// <summary>
/// How a time approval was approved.
/// </summary>
public static class TimeApprovalSources
{
    /// <summary>Through an Approvals request.</summary>
    public const string Approvals = "Approvals";

    /// <summary>By the approval of the same period's Workforce timesheet.</summary>
    public const string Timesheet = "Timesheet";
}

/// <summary>
/// The days of a person's approval period.
/// </summary>
/// <param name="Start">The first day.</param>
/// <param name="End">The last day.</param>
public sealed record TimeApprovalWindow(DateOnly Start, DateOnly End);

/// <summary>
/// The outcome of a command on a time approval.
/// </summary>
public sealed class TimeApprovalResult
{
    /// <summary>
    /// Gets or sets the approval as it is now.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets why the command was refused: one of <see cref="TimeApprovalErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets what stopped the command, for people.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the command was carried out.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    /// <summary>
    /// Makes a refused result.
    /// </summary>
    /// <param name="code">Why, one of <see cref="TimeApprovalErrors"/>.</param>
    /// <param name="error">Why, for people.</param>
    /// <param name="approval">The approval, if there is one.</param>
    /// <returns>The result.</returns>
    public static TimeApprovalResult Fail(string code, string error, TimeApproval approval = null)
        => new() { Code = code, Errors = [error], Approval = approval };
}

/// <summary>
/// Why a command on a time approval was refused. The codes are part of the API, so they never change.
/// </summary>
public static class TimeApprovalErrors
{
    /// <summary>The approval or the person doesn't exist.</summary>
    public const string NotFound = "not-found";

    /// <summary>The period is approved already.</summary>
    public const string AlreadyApproved = "already-approved";

    /// <summary>The period isn't submitted or approved, so there is nothing to recall.</summary>
    public const string NotApproved = "not-approved";

    /// <summary>A period submitted later also covers this time, so that one is recalled first.</summary>
    public const string CoveredByLaterPeriod = "covered-by-later-period";

    /// <summary>A billable item of the period is on an invoice, so it can't be recalled; correct it by a reversal.</summary>
    public const string AlreadyInvoiced = "already-invoiced";

    /// <summary>The period's time can't change.</summary>
    public const string EntryLocked = "entry-locked";

    /// <summary>The period has time still running.</summary>
    public const string OpenEntries = "open-entries";

    /// <summary>A day of the period has more than 24 hours of time, or an entry is longer than 24 hours.</summary>
    public const string OverDay = "over-24h";

    /// <summary>The period isn't open for submission.</summary>
    public const string NotOpen = "not-open";

    /// <summary>The person may not do it.</summary>
    public const string Forbidden = "forbidden";

    /// <summary>The period waits for its approval request, so only the request's approvers decide it.</summary>
    public const string RequestPending = "request-pending";

    /// <summary>Approvals refused the request.</summary>
    public const string RequestRefused = "request-refused";

    /// <summary>Someone else is changing the period.</summary>
    public const string Busy = "busy";
}

/// <summary>
/// A correction of an approved entry: what it becomes and why.
/// </summary>
public sealed class TimeEntryReversal
{
    /// <summary>
    /// Gets or sets the entry.
    /// </summary>
    public string EntryId { get; set; }

    /// <summary>
    /// Gets or sets the stage it becomes.
    /// </summary>
    public string StageId { get; set; }

    /// <summary>
    /// Gets or sets the start it becomes, in UTC.
    /// </summary>
    public DateTime StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end it becomes, in UTC.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets or sets the note it becomes.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the work role it becomes.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets why; required.
    /// </summary>
    public string Reason { get; set; }
}

/// <summary>
/// Which time approvals a person may see: everyone's, or those of some people.
/// </summary>
public sealed class TimeApprovalScope
{
    /// <summary>
    /// A scope that covers everyone.
    /// </summary>
    public static readonly TimeApprovalScope Everyone = new() { All = true };

    /// <summary>
    /// Gets or sets whether everyone is covered.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the people covered, by user id.
    /// </summary>
    public IReadOnlyCollection<string> UserIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the people covered, by staff record.
    /// </summary>
    public IReadOnlyCollection<string> StaffMemberIds { get; set; } = [];
}
