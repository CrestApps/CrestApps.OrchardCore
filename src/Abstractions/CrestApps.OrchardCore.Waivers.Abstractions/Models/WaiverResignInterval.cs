namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// How often a waiver document must be signed again.
/// </summary>
public sealed class WaiverResignInterval
{
    /// <summary>
    /// Gets or sets the kind of interval.
    /// </summary>
    public WaiverResignIntervalKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the number of days or months a signature counts for, with <see cref="WaiverResignIntervalKind.Days"/>
    /// and <see cref="WaiverResignIntervalKind.Months"/>.
    /// </summary>
    public int Value { get; set; }

    /// <summary>
    /// Gets or sets the month a new season starts in, from 1 to 12, with <see cref="WaiverResignIntervalKind.Season"/>.
    /// </summary>
    public int SeasonStartMonth { get; set; } = 1;

    /// <summary>
    /// Gets or sets the day of the month a new season starts on, with <see cref="WaiverResignIntervalKind.Season"/>.
    /// </summary>
    public int SeasonStartDay { get; set; } = 1;
}
