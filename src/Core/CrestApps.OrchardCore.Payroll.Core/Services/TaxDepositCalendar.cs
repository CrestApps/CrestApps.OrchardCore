using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The deposit periods of an agency and their due dates, with its working days.
/// </summary>
public sealed class TaxDepositCalendar
{
    private readonly IBankingCalendar _banking;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxDepositCalendar"/> class.
    /// </summary>
    /// <param name="banking">The banking days, for an agency that counts them.</param>
    public TaxDepositCalendar(IBankingCalendar banking)
    {
        _banking = banking;
    }

    /// <summary>
    /// Gets whether an agency counts a day as a working day.
    /// </summary>
    /// <param name="agency">The agency.</param>
    /// <param name="day">The day.</param>
    /// <returns>Whether it does.</returns>
    public bool IsWorkingDay(TaxAgency agency, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(agency);

        return day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
            && !agency.PublicHolidays.Contains(day)
            && agency.Holidays switch
            {
                TaxHolidays.FederalTax => !UnitedStatesTaxHolidays.IsHoliday(day),
                TaxHolidays.Banking => _banking.IsBusinessDay(day),
                _ => true,
            };
    }

    /// <summary>
    /// Adds working days to a day.
    /// </summary>
    /// <param name="agency">The agency.</param>
    /// <param name="day">The day.</param>
    /// <param name="count">How many.</param>
    /// <returns>The day that many working days later.</returns>
    public DateOnly AddWorkingDays(TaxAgency agency, DateOnly day, int count)
    {
        while (count > 0)
        {
            day = day.AddDays(1);

            if (IsWorkingDay(agency, day))
            {
                count--;
            }
        }

        return day;
    }

    /// <summary>
    /// Gets the deposit period of a pay date and its due date.
    /// </summary>
    /// <param name="agency">The agency.</param>
    /// <param name="schedule">The schedule (<see cref="DepositSchedules"/>).</param>
    /// <param name="payDate">The pay date.</param>
    /// <returns>The period and its due date.</returns>
    public (DateOnly Start, DateOnly End, DateOnly Due) Period(TaxAgency agency, string schedule, DateOnly payDate)
    {
        ArgumentNullException.ThrowIfNull(agency);

        var (start, end, due) = TaxLiabilityService.Period(schedule, payDate);

        if (schedule is not null && agency.Schedules.TryGetValue(schedule, out var rule))
        {
            var part = 0;

            if (rule.PartEnds.Count > 0)
            {
                (start, end, part) = PartOf(payDate, rule.PartEnds);
            }
            else if (schedule == DepositSchedules.Weekly)
            {
                end = payDate.AddDays(((int)rule.WeekEndsOn - (int)payDate.DayOfWeek + 7) % 7);
                start = end.AddDays(-6);
            }

            var when = (end.Month == 12 ? rule.YearEndDue : null)
                ?? (end.Month % 3 == 0 ? rule.QuarterEndDue : null)
                ?? (rule.Due.Count == 0 || rule.AfterPayrollFrom is not null ? null : rule.Due[Math.Min(part, rule.Due.Count - 1)]);

            due = when is null ? due : DueOf(agency, when, end);
        }

        while (agency.MovesToWorkingDay && !IsWorkingDay(agency, due))
        {
            due = due.AddDays(1);
        }

        return (start, end, due);
    }

    // The part of a month a day is in, from the last days of all the parts but the last one.
    internal static (DateOnly Start, DateOnly End, int Part) PartOf(DateOnly day, IList<int> ends)
    {
        var first = new DateOnly(day.Year, day.Month, 1);
        var part = ends.Count(end => day.Day > end);

        return (
            part == 0 ? first : first.AddDays(ends[part - 1]),
            part == ends.Count ? first.AddMonths(1).AddDays(-1) : first.AddDays(ends[part] - 1),
            part);
    }

    private DateOnly DueOf(TaxAgency agency, TaxDepositDue due, DateOnly end)
    {
        if (due.WorkingDays is { } workingDays)
        {
            return AddWorkingDays(agency, end, workingDays);
        }

        if (due.Days is { } days)
        {
            return end.AddDays(days);
        }

        var month = new DateOnly(end.Year, end.Month, 1).AddMonths(due.Months);
        var last = month.AddMonths(1).AddDays(-1);

        return due.Day is { } day && day < last.Day ? month.AddDays(day - 1) : last;
    }
}
