using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;

/// <summary>
/// A person's week (or pay period) of time, with what can be done with it.
/// </summary>
public class MyWeekViewModel
{
    /// <summary>
    /// Gets or sets the approval of the period, or <see langword="null"/> when it was never submitted.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period.
    /// </summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the time zone the days are counted in.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the days of the period.
    /// </summary>
    public IList<TimeApprovalDay> Days { get; set; } = [];

    /// <summary>
    /// Gets or sets every minute of the period.
    /// </summary>
    public int TotalMinutes { get; set; }

    /// <summary>
    /// Gets or sets the billable minutes of the period.
    /// </summary>
    public int BillableMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the period can be submitted now.
    /// </summary>
    public bool CanSubmit { get; set; }

    /// <summary>
    /// Gets or sets whether the period can be recalled now.
    /// </summary>
    public bool CanRecall { get; set; }

    /// <summary>
    /// Gets or sets why it can't be submitted yet, such as time still running.
    /// </summary>
    public string SubmitHint { get; set; }
}
