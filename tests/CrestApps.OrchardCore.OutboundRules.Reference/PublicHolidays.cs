namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// The public holidays of the states that don't allow selling on them, worked out from the day itself.
/// </summary>
public static class PublicHolidays
{
    /// <summary>
    /// Whether a day is a public holiday, or the working day it is kept on.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool Contains(string state, DateOnly day)
        => IsFixed(state, day) ||
            // What falls on a Saturday is also kept on the Friday before, and what falls on a Sunday on the Monday after.
            (day.DayOfWeek == DayOfWeek.Friday && IsFixed(state, day.AddDays(1))) ||
            (day.DayOfWeek == DayOfWeek.Monday && IsFixed(state, day.AddDays(-1))) ||
            IsMoving(state, day);

    private static bool IsFixed(string state, DateOnly day)
        => (day.Month, day.Day) is (1, 1) or (6, 19) or (7, 4) or (11, 11) or (12, 25) ||
            (state, day.Month, day.Day) is
                ("US-LA", 1, 8) or ("US-LA", 8, 30) or ("US-LA", 11, 1) or
                ("US-PA", 6, 14) or
                ("US-UT", 7, 24);

    private static bool IsMoving(string state, DateOnly day)
    {
        // Which Monday, Tuesday and so on of the month it is, and whether it is the last.
        var nth = ((day.Day - 1) / 7) + 1;
        var isLast = day.AddDays(7).Month != day.Month;

        if (day.DayOfWeek == DayOfWeek.Monday)
        {
            return (day.Month, nth) is (1, 3) or (2, 3) or (9, 1) or (10, 2) ||
                (day.Month == 5 && isLast) ||
                (state, day.Month, nth) is ("US-AL", 4, 4) or ("US-AL", 6, 1) or ("US-RI", 8, 2) ||
                (state == "US-MS" && day.Month == 4 && isLast);
        }

        var easter = GetEaster(day.Year);

        return day.DayOfWeek switch
        {
            DayOfWeek.Thursday => (day.Month, nth) is (11, 4),
            DayOfWeek.Friday => (state is "US-LA" or "US-PA" && day == easter.AddDays(-2)) ||
                (state == "US-LA" && day.Month == 11 && day.Day is >= 23 and <= 29),
            DayOfWeek.Tuesday => (state is "US-LA" or "US-AL" && day == easter.AddDays(-47)) ||
                (state is "US-PA" or "US-RI" && day.Month == 11 && day.Day is >= 2 and <= 8),
            _ => false,
        };
    }

    // Gauss's rule for the Gregorian calendar, which is right for the years 1900 to 2099.
    private static DateOnly GetEaster(int year)
    {
        var d = ((19 * (year % 19)) + 24) % 30;
        var e = ((2 * (year % 4)) + (4 * (year % 7)) + (6 * d) + 5) % 7;
        var days = d + e;

        if (days == 35 || (days == 34 && d == 28 && year % 19 > 10))
        {
            days -= 7;
        }

        return new DateOnly(year, 3, 22).AddDays(days);
    }
}
