using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Works out the days of legal holidays from their rules.
/// </summary>
public static class TaxHolidayDates
{
    /// <summary>
    /// The value of <see cref="TaxHoliday.Week"/> for the last weekday of the month.
    /// </summary>
    public const int LastWeek = 5;

    /// <summary>
    /// Gets whether the holidays an agency follows are a calendar of <see cref="TaxHoliday"/> records.
    /// </summary>
    /// <param name="holidays">What the agency follows (<see cref="TaxAgency.Holidays"/>).</param>
    /// <returns>Whether they are.</returns>
    public static bool IsCalendar(string holidays)
        => !string.IsNullOrEmpty(holidays) && holidays is not (TaxHolidays.Weekends or TaxHolidays.Banking);

    /// <summary>
    /// Gets whether a day is one of the holidays, on the day it is observed.
    /// </summary>
    /// <param name="holidays">The holidays.</param>
    /// <param name="day">The day.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsHoliday(IEnumerable<TaxHoliday> holidays, DateOnly day)
        => List(holidays, day.Year).Contains(day);

    /// <summary>
    /// Lists the holidays observed in a year, those of the years beside it included when they are observed in this one,
    /// such as January 1 on December 31.
    /// </summary>
    /// <param name="holidays">The holidays.</param>
    /// <param name="year">The year.</param>
    /// <returns>The days, in order.</returns>
    public static IReadOnlyList<DateOnly> List(IEnumerable<TaxHoliday> holidays, int year)
    {
        ArgumentNullException.ThrowIfNull(holidays);

        return [.. holidays
            .SelectMany(holiday => new[] { year - 1, year, year + 1 }.Select(candidate => DayOf(holiday, candidate)))
            .OfType<DateOnly>()
            .Where(day => day.Year == year)
            .Distinct()
            .Order()];
    }

    private static DateOnly? DayOf(TaxHoliday holiday, int year)
    {
        if (year < holiday.FirstYear || year > holiday.LastYear || (holiday.EveryYears > 1 && (year - (holiday.FirstYear ?? 0)) % holiday.EveryYears != 0))
        {
            return null;
        }

        if (holiday.Weekday is { } weekday)
        {
            return WeekdayOf(year, holiday.Month, weekday, holiday.Week ?? 1);
        }

        // February 29 is a day of some years only.
        if (holiday.Day is not { } number || number > DateTime.DaysInMonth(year, holiday.Month))
        {
            return null;
        }

        var day = new DateOnly(year, holiday.Month, number);

        return (holiday.Observance, day.DayOfWeek) switch
        {
            (TaxHolidayObservance.NearestWeekday, DayOfWeek.Saturday) => day.AddDays(-1),
            (TaxHolidayObservance.NextWeekday, DayOfWeek.Saturday) => day.AddDays(2),
            (TaxHolidayObservance.NearestWeekday or TaxHolidayObservance.NextWeekday, DayOfWeek.Sunday) => day.AddDays(1),
            _ => day,
        };
    }

    private static DateOnly WeekdayOf(int year, int month, DayOfWeek weekday, int week)
    {
        if (week >= LastWeek)
        {
            var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));

            return last.AddDays(-(((int)last.DayOfWeek - (int)weekday + 7) % 7));
        }

        var first = new DateOnly(year, month, 1);

        return first.AddDays((((int)weekday - (int)first.DayOfWeek + 7) % 7) + (7 * (week - 1)));
    }
}
