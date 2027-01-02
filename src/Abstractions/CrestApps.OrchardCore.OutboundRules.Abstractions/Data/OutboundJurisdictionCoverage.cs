namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// How well the rules of a place are known.
/// </summary>
public enum OutboundJurisdictionCoverage
{
    /// <summary>
    /// Nobody looked, so automated marketing into the place is refused.
    /// </summary>
    NotResearched,

    /// <summary>
    /// The place has rules of its own in the data.
    /// </summary>
    Researched,

    /// <summary>
    /// Somebody looked, and only the rules of the country apply.
    /// </summary>
    CountryOnly,
}
