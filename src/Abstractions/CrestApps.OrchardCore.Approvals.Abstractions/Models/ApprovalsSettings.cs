namespace CrestApps.OrchardCore.Approvals.Models;

/// <summary>
/// The Approvals site settings (<b>Settings &gt; Approvals</b>).
/// </summary>
public sealed class ApprovalsSettings
{
    /// <summary>
    /// The hours a decision link works by default.
    /// </summary>
    public const int DefaultDecisionLinkHours = 72;

    /// <summary>
    /// Gets or sets whether the notices that ask for a decision carry Approve and Reject links.
    /// </summary>
    public bool SendDecisionLinks { get; set; } = true;

    /// <summary>
    /// Gets or sets how many hours a decision link works, from 1 to 720.
    /// </summary>
    public int DecisionLinkHours { get; set; } = DefaultDecisionLinkHours;
}
