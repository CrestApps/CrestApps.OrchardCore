namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// Where the approval of an estimate stands.
/// </summary>
public enum EstimateApprovalStatus
{
    /// <summary>
    /// Waiting for a decision.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Approved: the offer approved can be sent.
    /// </summary>
    Approved = 1,

    /// <summary>
    /// Rejected: the estimate went back to a draft.
    /// </summary>
    Rejected = 2,
}
