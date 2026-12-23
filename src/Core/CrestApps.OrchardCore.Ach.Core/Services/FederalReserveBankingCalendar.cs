using System.Collections.Concurrent;
using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// The Federal Reserve's ACH calendar: weekdays, less the eleven federal holidays the Federal Reserve Banks observe. A
/// holiday on a Sunday is observed the next Monday; a holiday on a Saturday is not moved, so the Friday before stays a
/// business day. Juneteenth counts from 2021, the year it became a federal holiday.
/// </summary>
public sealed class FederalReserveBankingCalendar : IBankingCalendar
{
    private readonly ConcurrentDictionary<int, IReadOnlyList<BankingHoliday>> _holidays = new();

    /// <inheritdoc />
    public IReadOnlyList<BankingHoliday> GetHolidays(int year)
        => _holidays.GetOrAdd(year, BuildHolidays);

    /// <inheritdoc />
    public bool IsHoliday(DateOnly date)
        => GetHolidays(date.Year).Any(holiday => holiday.ObservedDate == date);

    /// <inheritdoc />
    public bool IsBusinessDay(DateOnly date)
        => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !IsHoliday(date);

    /// <inheritdoc />
    public DateOnly NextBusinessDay(DateOnly date)
    {
        var next = date.AddDays(1);

        while (!IsBusinessDay(next))
        {
            next = next.AddDays(1);
        }

        return next;
    }

    /// <inheritdoc />
    public DateOnly AddBusinessDays(DateOnly date, int businessDays)
    {
        var step = businessDays < 0 ? -1 : 1;
        var remaining = Math.Abs(businessDays);
        var current = date;

        while (remaining > 0)
        {
            current = current.AddDays(step);

            if (IsBusinessDay(current))
            {
                remaining--;
            }
        }

        return current;
    }

    /// <inheritdoc />
    public DateOnly GetSettlementDate(DateOnly effectiveDate)
        => IsBusinessDay(effectiveDate) ? effectiveDate : NextBusinessDay(effectiveDate);

    private static IReadOnlyList<BankingHoliday> BuildHolidays(int year)
    {
        var holidays = new List<BankingHoliday>
        {
            Fixed("New Year's Day", year, 1, 1),
            new("Birthday of Martin Luther King, Jr.", Nth(year, 1, DayOfWeek.Monday, 3), Nth(year, 1, DayOfWeek.Monday, 3)),
            new("Washington's Birthday", Nth(year, 2, DayOfWeek.Monday, 3), Nth(year, 2, DayOfWeek.Monday, 3)),
            new("Memorial Day", Last(year, 5, DayOfWeek.Monday), Last(year, 5, DayOfWeek.Monday)),
        };

        if (year >= 2021)
        {
            holidays.Add(Fixed("Juneteenth National Independence Day", year, 6, 19));
        }

        holidays.Add(Fixed("Independence Day", year, 7, 4));
        holidays.Add(new("Labor Day", Nth(year, 9, DayOfWeek.Monday, 1), Nth(year, 9, DayOfWeek.Monday, 1)));
        holidays.Add(new("Columbus Day", Nth(year, 10, DayOfWeek.Monday, 2), Nth(year, 10, DayOfWeek.Monday, 2)));
        holidays.Add(Fixed("Veterans Day", year, 11, 11));
        holidays.Add(new("Thanksgiving Day", Nth(year, 11, DayOfWeek.Thursday, 4), Nth(year, 11, DayOfWeek.Thursday, 4)));
        holidays.Add(Fixed("Christmas Day", year, 12, 25));

        return holidays;
    }

    // A holiday on a fixed date: a Sunday one is observed on Monday; a Saturday one is not moved.
    private static BankingHoliday Fixed(string name, int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);

        return new BankingHoliday(name, date, date.DayOfWeek == DayOfWeek.Sunday ? date.AddDays(1) : date);
    }

    private static DateOnly Nth(int year, int month, DayOfWeek dayOfWeek, int nth)
    {
        var first = new DateOnly(year, month, 1);
        var offset = ((int)dayOfWeek - (int)first.DayOfWeek + 7) % 7;

        return first.AddDays(offset + ((nth - 1) * 7));
    }

    private static DateOnly Last(int year, int month, DayOfWeek dayOfWeek)
    {
        var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var offset = ((int)last.DayOfWeek - (int)dayOfWeek + 7) % 7;

        return last.AddDays(-offset);
    }
}
