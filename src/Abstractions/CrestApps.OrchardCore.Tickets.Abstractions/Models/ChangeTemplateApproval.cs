namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// Why a standard change template may be used: the plan someone other than its writer approved. It is worth nothing for
/// another plan, so it lapses when the template's plan changes.
/// </summary>
public sealed class ChangeTemplateApproval
{
    /// <summary>
    /// Gets or sets the version of the plan that was approved.
    /// </summary>
    public string PlanVersion { get; set; }

    /// <summary>
    /// Gets or sets the user id of the person who approved it, or <see langword="null"/> when its plan comes from a
    /// change its CAB approved.
    /// </summary>
    public string ApprovedById { get; set; }

    /// <summary>
    /// Gets or sets the approval request of the change the plan comes from, or <see langword="null"/> when a person
    /// approved the template itself.
    /// </summary>
    public string ApprovalRequestId { get; set; }

    /// <summary>
    /// Gets or sets when it was approved, in UTC.
    /// </summary>
    public DateTime ApprovedUtc { get; set; }
}
