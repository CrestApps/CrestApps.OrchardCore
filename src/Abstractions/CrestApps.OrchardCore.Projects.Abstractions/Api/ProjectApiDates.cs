using System.Globalization;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// How the projects API writes and reads days.
/// </summary>
public static class ProjectApiDates
{
    /// <summary>
    /// The format of a day: yyyy-MM-dd.
    /// </summary>
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Writes a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns>The day as yyyy-MM-dd.</returns>
    public static string Format(DateOnly date)
        => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads a day.
    /// </summary>
    /// <param name="value">The day as yyyy-MM-dd.</param>
    /// <param name="date">The day.</param>
    /// <returns>Whether it was a day.</returns>
    public static bool TryParse(string value, out DateOnly date)
        => DateOnly.TryParseExact(value?.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
