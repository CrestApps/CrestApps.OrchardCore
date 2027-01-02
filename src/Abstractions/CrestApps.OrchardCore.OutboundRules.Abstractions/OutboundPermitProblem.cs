namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Why a permit can't be used.
/// </summary>
public enum OutboundPermitProblem
{
    /// <summary>
    /// The permit's record is gone, or a newer permit took its place.
    /// </summary>
    NotFound,

    /// <summary>
    /// The permit ended.
    /// </summary>
    Expired,

    /// <summary>
    /// The permit was used for this part of the attempt.
    /// </summary>
    AlreadyUsed,

    /// <summary>
    /// The permit is for another channel.
    /// </summary>
    OtherChannel,

    /// <summary>
    /// The permit is for another number.
    /// </summary>
    OtherDestination,

    /// <summary>
    /// The adapter shows a number the permit doesn't allow.
    /// </summary>
    CallerIdNotPermitted,

    /// <summary>
    /// The permit couldn't be checked.
    /// </summary>
    Unavailable,
}
