namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Says which decisions are listed.
/// </summary>
public enum OutboundDecisionKind
{
    /// <summary>
    /// Every decision.
    /// </summary>
    All,

    /// <summary>
    /// The contacts the rules allowed.
    /// </summary>
    Allowed,

    /// <summary>
    /// The contacts that have to wait.
    /// </summary>
    Later,

    /// <summary>
    /// The contacts the rules refused.
    /// </summary>
    Refused,

    /// <summary>
    /// The refusals a person set aside.
    /// </summary>
    Overridden,

    /// <summary>
    /// The contacts that missed something they had to do, such as saying that the voice is artificial.
    /// </summary>
    MissedObligation,
}
