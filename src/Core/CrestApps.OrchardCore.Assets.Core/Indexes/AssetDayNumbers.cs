namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Writes dates as the day numbers the asset indexes keep, such as 20261120.
/// </summary>
public static class AssetDayNumbers
{
    /// <summary>
    /// Gets a day's number.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    public static int? Of(DateOnly? date)
        => date is { } day ? (day.Year * 10_000) + (day.Month * 100) + day.Day : null;
}
