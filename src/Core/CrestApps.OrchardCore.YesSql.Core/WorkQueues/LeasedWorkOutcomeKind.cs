namespace CrestApps.OrchardCore.YesSql.Core.WorkQueues;

/// <summary>
/// The ways an attempt at an item of a leased work queue ends without an exception.
/// </summary>
public enum LeasedWorkOutcomeKind
{
    /// <summary>
    /// The work is done.
    /// </summary>
    Done,

    /// <summary>
    /// The work couldn't start yet, so the attempt doesn't count.
    /// </summary>
    Wait,

    /// <summary>
    /// The work can never succeed.
    /// </summary>
    GiveUp,
}
