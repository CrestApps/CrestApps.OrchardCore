namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// The settings of the time approval tasks; each task uses the ones it has.
/// </summary>
public class TimeApprovalTaskViewModel
{
    /// <summary>Gets or sets the person, by user id.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets a day of the period, yyyy-MM-dd.</summary>
    public string Date { get; set; }

    /// <summary>Gets or sets the approval, by id.</summary>
    public string ApprovalId { get; set; }

    /// <summary>Gets or sets why.</summary>
    public string Reason { get; set; }
}
