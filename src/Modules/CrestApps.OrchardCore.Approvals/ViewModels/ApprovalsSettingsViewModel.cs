namespace CrestApps.OrchardCore.Approvals.ViewModels;

/// <summary>
/// The editor of the Approvals settings.
/// </summary>
public class ApprovalsSettingsViewModel
{
    /// <summary>
    /// Gets or sets whether the notices that ask for a decision carry Approve and Reject links.
    /// </summary>
    public bool SendDecisionLinks { get; set; }

    /// <summary>
    /// Gets or sets how many hours a decision link works.
    /// </summary>
    public int DecisionLinkHours { get; set; }
}
