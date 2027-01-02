namespace CrestApps.OrchardCore.Rates.Models;

/// <summary>
/// A rate of a card: for a work role, a Time Tracker stage, or both.
/// </summary>
public sealed class RateLine
{
    /// <summary>
    /// Gets or sets the work role, or <see langword="null"/> for any role.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the Time Tracker stage, or <see langword="null"/> for any stage. A multiplier line names one.
    /// </summary>
    public string TimeStageId { get; set; }

    /// <summary>
    /// Gets or sets whether <see cref="Value"/> is an amount or a factor.
    /// </summary>
    public RateLineKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the hourly amount in the card's currency, or the factor the role's rate is multiplied by.
    /// </summary>
    public decimal Value { get; set; }
}
