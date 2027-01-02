namespace CrestApps.OrchardCore.Rates.Models;

/// <summary>
/// What a rate line's value is.
/// </summary>
public enum RateLineKind
{
    /// <summary>An hourly amount in the card's currency.</summary>
    Fixed,

    /// <summary>A factor the role's rate is multiplied by, such as 1.5 after hours.</summary>
    Multiplier,
}
