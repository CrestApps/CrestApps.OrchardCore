namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// Which rules a past decision is checked with.
/// </summary>
public enum OutboundAuditRules
{
    /// <summary>
    /// Today's rules and today's reviews of them: what would be decided now with what was known then.
    /// </summary>
    Today,

    /// <summary>
    /// The rules the decision was made with: the answer has to be the same.
    /// </summary>
    OfThatTime,
}
