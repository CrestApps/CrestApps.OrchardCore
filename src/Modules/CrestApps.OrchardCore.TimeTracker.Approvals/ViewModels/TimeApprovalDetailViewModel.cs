using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;

/// <summary>
/// The cards of a time approval's page.
/// </summary>
public class TimeApprovalDetailViewModel
{
    /// <summary>
    /// Gets or sets the approval.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets the days of its period.
    /// </summary>
    public IList<TimeApprovalDay> Days { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was submitted, in the viewer's time.
    /// </summary>
    public DateTime? SubmittedLocal { get; set; }

    /// <summary>
    /// Gets or sets when it was decided, in the viewer's time.
    /// </summary>
    public DateTime? DecidedLocal { get; set; }

    /// <summary>
    /// Gets or sets when it was posted, in the viewer's time.
    /// </summary>
    public DateTime? PostedLocal { get; set; }

    /// <summary>
    /// Gets or sets its history, with each time in the viewer's time.
    /// </summary>
    public IList<(TimeApprovalChange Change, DateTime Local)> History { get; set; } = [];
}
