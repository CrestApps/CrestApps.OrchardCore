using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.OutboundRules.Data;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Turns the legal holidays of a place into the closed dates of a business hours schedule.
/// </summary>
public static class OutboundHolidayCalendar
{
    /// <summary>
    /// Returns the closed dates of some years.
    /// </summary>
    /// <param name="holidays">The holidays.</param>
    /// <param name="fromYear">The first year.</param>
    /// <param name="toYear">The last year.</param>
    public static IReadOnlyList<HoursDateException> GetClosedDates(IEnumerable<OutboundHoliday> holidays, int fromYear, int toYear)
    {
        ArgumentNullException.ThrowIfNull(holidays);

        var dates = new SortedDictionary<DateOnly, string>();

        foreach (var holiday in holidays)
        {
            foreach (var date in holiday.Dates.Where(date => date.Year >= fromYear && date.Year <= toYear))
            {
                dates.TryAdd(date, holiday.Name);
            }

            // One more year on both sides: a New Year's Day on a Saturday is kept on the Friday of the year before.
            for (var year = fromYear - 1; year <= toYear + 1; year++)
            {
                if (year < holiday.FromYear || year > holiday.ToYear)
                {
                    continue;
                }

                foreach (var date in GetDates(holiday, year).Where(date => date.Year >= fromYear && date.Year <= toYear))
                {
                    dates.TryAdd(date, holiday.Name);
                }
            }
        }

        return dates
            .Select(pair => new HoursDateException
            {
                Date = pair.Key,
                Name = pair.Value,
                Closed = true,
            })
            .ToArray();
    }

    private static IEnumerable<DateOnly> GetDates(OutboundHoliday holiday, int year)
    {
        if (holiday.DaysFromEaster is int days)
        {
            yield return GetEasterSunday(year).AddDays(days);

            yield break;
        }

        if (holiday.Month is not int month)
        {
            yield break;
        }

        if (holiday.Weekday is DayOfWeek weekday)
        {
            if (GetWeekday(year, month, weekday, holiday.Occurrence ?? 1) is DateOnly computed)
            {
                yield return computed.AddDays(holiday.OffsetDays);
            }

            yield break;
        }

        if (holiday.Day is not int day || day > DateTime.DaysInMonth(year, month))
        {
            yield break;
        }

        var date = new DateOnly(year, month, day);

        yield return date;

        if (holiday.ObservedOnWeekday)
        {
            if (date.DayOfWeek == DayOfWeek.Saturday)
            {
                yield return date.AddDays(-1);
            }
            else if (date.DayOfWeek == DayOfWeek.Sunday)
            {
                yield return date.AddDays(1);
            }
        }
    }

    private static DateOnly? GetWeekday(int year, int month, DayOfWeek weekday, int occurrence)
    {
        if (occurrence == -1)
        {
            var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));

            return last.AddDays(-(((int)last.DayOfWeek - (int)weekday + 7) % 7));
        }

        var first = new DateOnly(year, month, 1);
        var date = first.AddDays((((int)weekday - (int)first.DayOfWeek + 7) % 7) + (7 * (occurrence - 1)));

        return date.Month == month ? date : null;
    }

    // The anonymous Gregorian algorithm.
    private static DateOnly GetEasterSunday(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var month = (h + l - (7 * m) + 114) / 31;
        var day = ((h + l - (7 * m) + 114) % 31) + 1;

        return new DateOnly(year, month, day);
    }
}
