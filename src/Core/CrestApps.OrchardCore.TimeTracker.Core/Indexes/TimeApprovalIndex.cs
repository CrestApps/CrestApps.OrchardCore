using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Core.Indexes;

/// <summary>
/// Indexes time approvals by person, period and status.
/// </summary>
public sealed class TimeApprovalIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the person's staff record.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period, at midnight UTC.
    /// </summary>
    public DateTime PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period, at midnight UTC.
    /// </summary>
    public DateTime PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets when the period starts, in UTC.
    /// </summary>
    public DateTime PeriodStartUtc { get; set; }

    /// <summary>
    /// Gets or sets when the period ends, in UTC.
    /// </summary>
    public DateTime PeriodEndUtc { get; set; }

    /// <summary>
    /// Gets or sets the status, the name of a <see cref="TimeApprovalStatus"/>.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets whether the period's time is locked.
    /// </summary>
    public bool IsLocked { get; set; }

    /// <summary>
    /// Gets or sets the Approvals request of the last submission.
    /// </summary>
    public string ApprovalRequestId { get; set; }

    /// <summary>
    /// Gets or sets when it was last submitted, in UTC.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }
}
