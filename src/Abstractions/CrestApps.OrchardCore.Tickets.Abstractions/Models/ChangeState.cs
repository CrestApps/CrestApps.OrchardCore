namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// Where a change is in its life.
/// </summary>
public enum ChangeState
{
    /// <summary>
    /// Being written.
    /// </summary>
    Draft,

    /// <summary>
    /// Submitted; its risk is assessed.
    /// </summary>
    Assessment,

    /// <summary>
    /// Waiting for its CAB.
    /// </summary>
    AwaitingApproval,

    /// <summary>
    /// Every CAB stage approved it.
    /// </summary>
    Approved,

    /// <summary>
    /// A CAB stage rejected it.
    /// </summary>
    Rejected,

    /// <summary>
    /// Approved and planned in a window.
    /// </summary>
    Scheduled,

    /// <summary>
    /// Being carried out.
    /// </summary>
    Implementing,

    /// <summary>
    /// Carried out.
    /// </summary>
    Implemented,

    /// <summary>
    /// Failed and undone.
    /// </summary>
    BackedOut,

    /// <summary>
    /// Being reviewed after it was carried out or backed out.
    /// </summary>
    Review,

    /// <summary>
    /// Finished.
    /// </summary>
    Closed,
}
