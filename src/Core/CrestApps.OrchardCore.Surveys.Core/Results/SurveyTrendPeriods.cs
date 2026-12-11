namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// The periods a trend of survey answers groups by (day, week or month), and the grouping itself: each value falls in
/// the period of its local day. Weeks start on the site's first day of the week, as the weekly response limits count
/// them, whatever the viewer's culture.
/// </summary>
public static class SurveyTrendPeriods
{
    /// <summary>
    /// By day.
    /// </summary>
    public const string Day = "day";

    /// <summary>
    /// By week.
    /// </summary>
    public const string Week = "week";

    /// <summary>
    /// By month.
    /// </summary>
    public const string Month = "month";

    /// <summary>
    /// Gets every period.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [Day, Week, Month];

    /// <summary>
    /// Gets whether a period is one of <see cref="All"/>.
    /// </summary>
    /// <param name="period">The period.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsValid(string period)
        => period is Day or Week or Month;

    /// <summary>
    /// Gets the first day of the period a local day falls in. Any period but a day or a month is a week.
    /// </summary>
    /// <param name="localDay">The local day.</param>
    /// <param name="period">The period.</param>
    /// <param name="firstDayOfWeek">The site's first day of the week.</param>
    /// <returns>The first day of the period.</returns>
    public static DateTime Start(DateTime localDay, string period, DayOfWeek firstDayOfWeek)
    {
        var day = localDay.Date;

        return period switch
        {
            Day => day,
            Month => new DateTime(day.Year, day.Month, 1, 0, 0, 0, DateTimeKind.Unspecified),
            _ => day.AddDays(-(((int)day.DayOfWeek - (int)firstDayOfWeek + 7) % 7)),
        };
    }

    /// <summary>
    /// Groups values by the period their local day falls in, oldest period first.
    /// </summary>
    /// <param name="values">The UTC time and the value of each answer.</param>
    /// <param name="period">The period.</param>
    /// <param name="firstDayOfWeek">The site's first day of the week.</param>
    /// <param name="localDay">Gets the local day of a UTC time: the site's day for an anonymous survey, never the viewer's,
    /// so a viewer who steps their own time zone can't watch an answer move between periods and learn its hour.</param>
    /// <returns>The periods that have values.</returns>
    public static async Task<IReadOnlyList<SurveyTrendBucket>> BucketAsync(IEnumerable<(DateTime Utc, decimal Value)> values, string period, DayOfWeek firstDayOfWeek, Func<DateTime, Task<DateTime>> localDay)
    {
        ArgumentNullException.ThrowIfNull(localDay);

        var buckets = new SortedDictionary<DateTime, List<decimal>>();

        foreach (var (utc, value) in values ?? [])
        {
            var key = Start(await localDay(utc), period, firstDayOfWeek);

            if (!buckets.TryGetValue(key, out var list))
            {
                buckets[key] = list = [];
            }

            list.Add(value);
        }

        return buckets.Select(pair => new SurveyTrendBucket(pair.Key, pair.Value)).ToList();
    }
}
