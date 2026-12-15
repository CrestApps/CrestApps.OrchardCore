namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// The kinds of re-sign interval. The values are stored, so they never change.
/// </summary>
public enum WaiverResignIntervalKind
{
    /// <summary>
    /// A signature counts until a new version asks for a new one.
    /// </summary>
    Never = 0,

    /// <summary>
    /// A signature counts for a number of days.
    /// </summary>
    Days = 1,

    /// <summary>
    /// A signature counts for a number of months.
    /// </summary>
    Months = 2,

    /// <summary>
    /// A signature counts until the next season starts, on a day of the year in the site's time zone.
    /// </summary>
    Season = 3,
}
