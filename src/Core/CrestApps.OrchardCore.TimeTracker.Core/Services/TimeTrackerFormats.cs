using System.Globalization;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// The one way time pages, reports and the approval pages write hours and times of day, so My Time, My Week,
/// the time entries list and the reports read the same: hours as a decimal number (7.50) and a time of day in the user's
/// culture (9:00 AM or 09:00).
/// </summary>
public static class TimeTrackerFormats
{
    /// <summary>
    /// Writes minutes as decimal hours, such as 7.50 for seven hours and a half.
    /// </summary>
    /// <param name="minutes">The minutes.</param>
    /// <param name="culture">The culture; the current one when <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    public static string Hours(decimal minutes, CultureInfo culture = null)
        => (Math.Round(minutes) / 60m).ToString("0.00", culture ?? CultureInfo.CurrentCulture);

    /// <summary>
    /// Writes a wall-clock time as a time of day, in the culture's short time pattern.
    /// </summary>
    /// <param name="local">The wall-clock time.</param>
    /// <param name="culture">The culture; the current one when <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    public static string Time(DateTime local, CultureInfo culture = null)
        => local.ToString("t", culture ?? CultureInfo.CurrentCulture);

    /// <summary>
    /// Writes a wall-clock time as its day and its time of day, such as "Tue 15 Dec, 9:00 AM".
    /// </summary>
    /// <param name="local">The wall-clock time.</param>
    /// <param name="culture">The culture; the current one when <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    public static string DayAndTime(DateTime local, CultureInfo culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;

        return string.Concat(local.ToString("ddd d MMM", culture), ", ", local.ToString("t", culture));
    }
}
