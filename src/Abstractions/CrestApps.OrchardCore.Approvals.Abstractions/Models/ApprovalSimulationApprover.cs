namespace CrestApps.OrchardCore.Approvals.Models;

/// <summary>
/// A person a simulated stage would ask.
/// </summary>
public sealed class ApprovalSimulationApprover
{
    /// <summary>
    /// Gets or sets their user id.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the user id of the approver they would decide for, through a delegation; <see langword="null"/>
    /// for an approver in their own right.
    /// </summary>
    public string OnBehalfOfUserId { get; set; }
}
