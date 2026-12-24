using System.Globalization;

namespace CrestApps.OrchardCore.Reports.Designer;

/// <summary>
/// Resolves the calendar periods a relative date filter can keep, as Tableau's relative dates do: the current, the
/// previous or the next day, week, month, quarter or year, a period to date, or the last or next number of them. A
/// filter value is either a number of days back (kept by the <c>InLastDays</c> operator) or one of these tokens:
/// <list type="bullet">
/// <item><c>this:{unit}</c>, <c>previous:{unit}</c>, <c>next:{unit}</c>: the whole current, previous or next period.</item>
/// <item><c>todate:{unit}</c>: from the start of the current period to today.</item>
/// <item><c>last:{n}:{unit}</c>: the current period and the <c>n - 1</c> before it, such as the last 3 months.</item>
/// <item><c>next:{n}:{unit}</c>: the next <c>n</c> periods, after the current one.</item>
/// </list>
/// The units are <c>day</c>, <c>week</c>, <c>month</c>, <c>quarter</c> and <c>year</c>.
/// </summary>
public static class ReportRelativeDates
{
    /// <summary>
    /// The most periods a token may count back or ahead.
    /// </summary>
    public const int MaxCount = 1000;

    private static readonly string[] _units = ["day", "week", "month", "quarter", "year"];

    /// <summary>
    /// Determines whether a value is a period token rather than a number of days.
    /// </summary>
    /// <param name="value">The filter value.</param>
    /// <returns><see langword="true"/> for a period token this class can resolve.</returns>
    public static bool IsPeriod(string value)
    {
        return TryResolve(value, new DateOnly(2000, 1, 1), DayOfWeek.Monday, out _, out _);
    }

    /// <summary>
    /// Resolves a period token to the first and last days it covers.
    /// </summary>
    /// <param name="value">The token, such as <c>this:month</c> or <c>last:3:month</c>.</param>
    /// <param name="today">Today, in the site's time zone.</param>
    /// <param name="firstDayOfWeek">The day weeks start on.</param>
    /// <param name="firstDay">The first day covered when successful.</param>
    /// <param name="lastDay">The last day covered, whole, when successful.</param>
    /// <returns><see langword="true"/> when the value is a period token.</returns>
    public static bool TryResolve(string value, DateOnly today, DayOfWeek firstDayOfWeek, out DateOnly firstDay, out DateOnly lastDay)
    {
        firstDay = default;
        lastDay = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Trim().ToLowerInvariant().Split(':');
        var count = 1;
        string kind;
        string unit;

        if (parts.Length == 2)
        {
            kind = parts[0];
            unit = parts[1];

            if (kind is not ("this" or "previous" or "next" or "todate"))
            {
                return false;
            }
        }
        else if (parts.Length == 3)
        {
            kind = parts[0];
            unit = parts[2];

            if (kind is not ("last" or "next") ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out count) ||
                count < 1 ||
                count > MaxCount)
            {
                return false;
            }

            kind += "-n";
        }
        else
        {
            return false;
        }

        if (Array.IndexOf(_units, unit) < 0 || (kind == "todate" && unit == "day"))
        {
            return false;
        }

        var start = StartOf(today, unit, firstDayOfWeek);

        switch (kind)
        {
            case "this":
                firstDay = start;
                lastDay = Add(start, unit, 1).AddDays(-1);
                break;

            case "previous":
                firstDay = Add(start, unit, -1);
                lastDay = start.AddDays(-1);
                break;

            case "next":
                firstDay = Add(start, unit, 1);
                lastDay = Add(start, unit, 2).AddDays(-1);
                break;

            case "todate":
                firstDay = start;
                lastDay = today;
                break;

            case "last-n":
                firstDay = Add(start, unit, 1 - count);
                lastDay = Add(start, unit, 1).AddDays(-1);
                break;

            default:
                firstDay = Add(start, unit, 1);
                lastDay = Add(start, unit, count + 1).AddDays(-1);
                break;
        }

        return true;
    }

    /// <summary>
    /// Resolves a period token to the values of a date range filter: the first and last days as <c>yyyy-MM-dd</c>.
    /// </summary>
    /// <param name="value">The token.</param>
    /// <param name="today">Today, in the site's time zone.</param>
    /// <param name="firstDayOfWeek">The day weeks start on.</param>
    /// <returns>The two filter values, or <see langword="null"/> when the value is not a period token.</returns>
    public static IList<string> ToRangeValues(string value, DateOnly today, DayOfWeek firstDayOfWeek)
    {
        if (!TryResolve(value, today, firstDayOfWeek, out var firstDay, out var lastDay))
        {
            return null;
        }

        return
        [
            firstDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ];
    }

    private static DateOnly StartOf(DateOnly day, string unit, DayOfWeek firstDayOfWeek)
    {
        return unit switch
        {
            "week" => day.AddDays(-(((int)day.DayOfWeek - (int)firstDayOfWeek + 7) % 7)),
            "month" => new DateOnly(day.Year, day.Month, 1),
            "quarter" => new DateOnly(day.Year, ((day.Month - 1) / 3 * 3) + 1, 1),
            "year" => new DateOnly(day.Year, 1, 1),
            _ => day,
        };
    }

    private static DateOnly Add(DateOnly day, string unit, int count)
    {
        // Periods past the calendar are clamped to it rather than failing.
        try
        {
            return unit switch
            {
                "week" => day.AddDays(7 * count),
                "month" => day.AddMonths(count),
                "quarter" => day.AddMonths(3 * count),
                "year" => day.AddYears(count),
                _ => day.AddDays(count),
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return count < 0 ? DateOnly.MinValue : DateOnly.MaxValue;
        }
    }
}
