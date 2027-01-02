using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.TimeTracker.Models;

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
