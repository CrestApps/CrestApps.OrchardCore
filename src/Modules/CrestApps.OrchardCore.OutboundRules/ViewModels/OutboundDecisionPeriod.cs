namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Says from when decisions are listed.
/// </summary>
public enum OutboundDecisionPeriod
{
    /// <summary>
    /// Every decision that is kept.
    /// </summary>
    All,

    /// <summary>
    /// The decisions of today.
    /// </summary>
    Today,

    /// <summary>
    /// The decisions of today and the six days before.
    /// </summary>
    Week,

    /// <summary>
    /// The decisions of today and the 29 days before.
    /// </summary>
    Month,
}
