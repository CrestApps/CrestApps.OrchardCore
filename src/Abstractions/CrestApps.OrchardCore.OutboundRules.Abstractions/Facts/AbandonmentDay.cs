namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// One day of a campaign's answered calls.
/// </summary>
public sealed class AbandonmentDay
{
    /// <summary>
    /// Gets or sets the day, in UTC.
    /// </summary>
    public DateOnly Day { get; set; }

    /// <summary>
    /// Gets or sets how many calls a person answered.
    /// </summary>
    public int Answered { get; set; }

    /// <summary>
    /// Gets or sets how many of them reached nobody in time.
    /// </summary>
    public int Abandoned { get; set; }
}
