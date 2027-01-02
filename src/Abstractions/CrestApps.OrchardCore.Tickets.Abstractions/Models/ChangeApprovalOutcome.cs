namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// Where a change's approval stands.
/// </summary>
public enum ChangeApprovalOutcome
{
    /// <summary>
    /// No approval was asked.
    /// </summary>
    None,

    /// <summary>
    /// Waiting for the CAB.
    /// </summary>
    Pending,

    /// <summary>
    /// Approved.
    /// </summary>
    Approved,

    /// <summary>
    /// Rejected.
    /// </summary>
    Rejected,
}
