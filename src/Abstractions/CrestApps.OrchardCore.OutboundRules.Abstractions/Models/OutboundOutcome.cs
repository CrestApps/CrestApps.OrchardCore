namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// What was decided about a contact, or what one rule says about it. The order is the strictness.
/// </summary>
public enum OutboundOutcome
{
    /// <summary>
    /// The contact may be made now.
    /// </summary>
    Allowed,

    /// <summary>
    /// The contact may not be made yet; the decision says from when it can be asked again.
    /// </summary>
    NotBefore,

    /// <summary>
    /// The contact may not be made.
    /// </summary>
    Refused,
}
