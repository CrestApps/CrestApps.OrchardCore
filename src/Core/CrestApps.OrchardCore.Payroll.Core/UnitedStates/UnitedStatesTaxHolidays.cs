namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The legal holidays that move a federal tax deposit: those of the District of Columbia (Publication 15, section 11,
/// "Deposits due on business days only"). They are not the banking holidays of an ACH file: they add Emancipation Day and
/// Inauguration Day, and a holiday on a Saturday is observed on the Friday before.
/// </summary>
public static class UnitedStatesTaxHolidays
{
    /// <summary>
    /// Gets whether a day is a legal holiday, on the day it is observed.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsHoliday(DateOnly day)
        => List(day.Year).Contains(day);

    /// <summary>
    /// Lists the legal holidays observed in a year, New Year's Day of the next year included when it is observed on
    /// December 31.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <returns>The days, in order.</returns>
    public static IReadOnlyList<DateOnly> List(int year)
    {
        var days = new List<DateOnly>
        {
            Observed(new DateOnly(year, 1, 1)),
            Weekday(year, 1, DayOfWeek.Monday, 3),
            Weekday(year, 2, DayOfWeek.Monday, 3),
            Observed(new DateOnly(year, 4, 16)),
            LastMonday(year, 5),
            Observed(new DateOnly(year, 6, 19)),
            Observed(new DateOnly(year, 7, 4)),
            Weekday(year, 9, DayOfWeek.Monday, 1),
            Weekday(year, 10, DayOfWeek.Monday, 2),
            Observed(new DateOnly(year, 11, 11)),
            Weekday(year, 11, DayOfWeek.Thursday, 4),
            Observed(new DateOnly(year, 12, 25)),
            Observed(new DateOnly(year + 1, 1, 1)),
        };

        // The January 20 after a presidential election.
        if (year % 4 == 1)
        {
            days.Add(Observed(new DateOnly(year, 1, 20)));
        }

        return [.. days.Where(day => day.Year == year).Distinct().Order()];
    }

    private static DateOnly Observed(DateOnly day)
        => day.DayOfWeek switch
        {
            DayOfWeek.Saturday => day.AddDays(-1),
            DayOfWeek.Sunday => day.AddDays(1),
            _ => day,
        };

    private static DateOnly Weekday(int year, int month, DayOfWeek weekday, int number)
    {
        var first = new DateOnly(year, month, 1);

        return first.AddDays((((int)weekday - (int)first.DayOfWeek + 7) % 7) + (7 * (number - 1)));
    }

    private static DateOnly LastMonday(int year, int month)
    {
        var last = new DateOnly(year, month, 1).AddMonths(1).AddDays(-1);

        return last.AddDays(-(((int)last.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7));
    }
}
