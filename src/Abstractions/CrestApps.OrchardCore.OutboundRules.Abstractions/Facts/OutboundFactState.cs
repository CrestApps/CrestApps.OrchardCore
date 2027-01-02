namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// How much a fact source could say.
/// </summary>
public enum OutboundFactState
{
    /// <summary>
    /// The fact is known.
    /// </summary>
    Known,

    /// <summary>
    /// The source works, and it doesn't know: asking again won't help.
    /// </summary>
    Unknown,

    /// <summary>
    /// The source couldn't be asked: asking again later may help.
    /// </summary>
    Unavailable,
}
