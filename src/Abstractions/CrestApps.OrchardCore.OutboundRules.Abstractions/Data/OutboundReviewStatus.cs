namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// The state of a rule's review.
/// </summary>
public enum OutboundReviewStatus
{
    /// <summary>
    /// No lawyer read it.
    /// </summary>
    Unreviewed,

    /// <summary>
    /// A lawyer read it.
    /// </summary>
    Reviewed,

    /// <summary>
    /// The day to look again has passed.
    /// </summary>
    Expired,
}
