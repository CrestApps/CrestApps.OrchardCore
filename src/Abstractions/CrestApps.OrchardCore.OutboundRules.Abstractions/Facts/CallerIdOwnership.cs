namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Whose a number to show is.
/// </summary>
public enum CallerIdOwnership
{
    /// <summary>
    /// Nobody vouches for it.
    /// </summary>
    NotOwned,

    /// <summary>
    /// It is one of the site's numbers.
    /// </summary>
    Owned,

    /// <summary>
    /// It belongs to somebody else who proved it, such as on the carrier's verified list.
    /// </summary>
    Verified,

    /// <summary>
    /// It is the number of the caller whose call is forwarded.
    /// </summary>
    OriginalCaller,
}
