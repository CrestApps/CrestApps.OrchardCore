namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// The type of a change.
/// </summary>
public enum ChangeType
{
    /// <summary>
    /// A routine, low-risk change made from a template; pre-approved.
    /// </summary>
    Standard,

    /// <summary>
    /// A change its CAB approves before it is scheduled.
    /// </summary>
    Normal,

    /// <summary>
    /// A change that can't wait: implemented at once, approved after.
    /// </summary>
    Emergency,
}
