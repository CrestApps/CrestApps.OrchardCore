using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Puts the taxes of each pay day in the deposits an agency's rules ask for: the periods of the schedule, cut at the
/// quarter's end and at a next-day deposit, with the small amounts that may wait for the return or a later quarter.
/// </summary>
public static class TaxDepositCalculator
{
    /// <summary>
    /// Works out the deposits of an agency's taxes.
    /// </summary>
    /// <param name="calendar">The deposit calendar.</param>
    /// <param name="agency">The agency.</param>
    /// <param name="schedule">The employer's schedule (<see cref="DepositSchedules"/>).</param>
    /// <param name="days">What the pay of each day owes, those the rules look back to included.</param>
    /// <param name="today">Today, on the site: whether a quarter is over decides if its small amounts may wait.</param>
    /// <param name="federal">The federal deposit of a day, for a state that follows it, or <see langword="null"/>.</param>
    /// <returns>The deposits, by period.</returns>
    public static IReadOnlyList<TaxLiabilityPeriod> Calculate(
        TaxDepositCalendar calendar,
        TaxAgency agency,
        string schedule,
        IEnumerable<TaxDepositDay> days,
        DateOnly today,
        Func<DateOnly, TaxLiabilityPeriod> federal = null)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(agency);
        ArgumentNullException.ThrowIfNull(days);

        var periods = Periods(calendar, agency, schedule, days, federal);

        if (agency.NoDueDate)
        {
            foreach (var period in periods)
            {
                period.DueDate = period.PeriodEnd;
                period.Reason = TaxDueReason.NoDueDate;
            }

            return periods;
        }

        WaitForQuarter(calendar, agency, periods);
        WaitForReturn(calendar, agency, periods, today);
        Carry(calendar, agency, periods, today);

        return periods;
    }

    private static List<TaxLiabilityPeriod> Periods(
        TaxDepositCalendar calendar,
        TaxAgency agency,
        string schedule,
        IEnumerable<TaxDepositDay> days,
        Func<DateOnly, TaxLiabilityPeriod> federal)
    {
        var periods = new List<TaxLiabilityPeriod>();
        TaxLiabilityPeriod current = null;
        DateOnly? deposited = null;
        DateOnly? changedUntil = null;

        foreach (var day in days.GroupBy(day => day.Day).OrderBy(group => group.Key))
        {
            // A monthly depositor with a next-day deposit follows the other schedule from the day after it.
            var follows = changedUntil >= day.Key && schedule == DepositSchedules.Monthly ? agency.ScheduleAfterNextDay : schedule;
            var next = NewPeriod(calendar, agency, follows, day.Key, federal);

            if (deposited >= next.PeriodStart)
            {
                next.PeriodStart = deposited.Value.AddDays(1);
            }

            if (current is null || current.PeriodStart != next.PeriodStart || current.PeriodEnd != next.PeriodEnd)
            {
                current = next;
                current.Currency = day.First().Currency;
                periods.Add(current);
            }

            current.EmployeeTaxes += day.Sum(tax => tax.Employee);
            current.EmployerTaxes += day.Sum(tax => tax.Employer);

            var rule = RuleOf(agency, follows);

            if (rule?.AfterPayrollFrom is { } amount)
            {
                if (current.Owed < amount)
                {
                    continue;
                }

                current.DueDate = calendar.AddWorkingDays(agency, day.Key, rule.Due[0].WorkingDays ?? 1);
                current.Reason = TaxDueReason.Schedule;
            }
            else if (agency.NextDayFrom is { } nextDay && current.Owed >= nextDay)
            {
                current.DueDate = calendar.AddWorkingDays(agency, day.Key, 1);
                current.Reason = TaxDueReason.NextDay;

                if (agency.ScheduleAfterNextDay is not null)
                {
                    changedUntil = new DateOnly(day.Key.Year + 1, 12, 31);
                }
            }
            else
            {
                continue;
            }

            // Stop adding up at the end of that day, and start again the next one.
            current.PeriodEnd = day.Key;
            deposited = day.Key;
            current = null;
        }

        return periods;
    }

    private static TaxLiabilityPeriod NewPeriod(TaxDepositCalendar calendar, TaxAgency agency, string schedule, DateOnly day, Func<DateOnly, TaxLiabilityPeriod> federal)
    {
        var (start, end, due) = calendar.Period(agency, schedule, day);
        var reason = RuleOf(agency, schedule)?.AfterPayrollFrom is null ? TaxDueReason.Schedule : TaxDueReason.WithReturn;

        if (schedule == DepositSchedules.Federal && federal?.Invoke(day) is { } deposit)
        {
            (start, end, due, reason) = (deposit.PeriodStart, deposit.PeriodEnd, deposit.DueDate, deposit.Reason);
        }

        if (agency.CutAtQuarterEnd)
        {
            // Two return periods in one deposit period are two deposits, due on the same day.
            var (returnStart, returnEnd, _) = calendar.Period(agency, ReturnSchedule(agency), day);

            start = start < returnStart ? returnStart : start;
            end = end > returnEnd ? returnEnd : end;
        }

        return new TaxLiabilityPeriod
        {
            Jurisdiction = agency.Jurisdiction,
            Group = agency.Group,
            Agency = agency.Code,
            AgencyName = agency.Name,
            Schedule = schedule,
            PeriodStart = start,
            PeriodEnd = end,
            DueDate = due,
            Reason = reason,
        };
    }

    // A period with less than the agency's amount is paid with the quarter.
    private static void WaitForQuarter(TaxDepositCalendar calendar, TaxAgency agency, List<TaxLiabilityPeriod> periods)
    {
        foreach (var period in periods.Where(period => RuleOf(agency, period.Schedule)?.Above is { } above && period.Owed <= above))
        {
            var (_, _, due) = calendar.Period(agency, DepositSchedules.Quarterly, period.PeriodEnd);

            period.DueDate = due;
            period.Reason = TaxDueReason.WithReturn;
        }
    }

    // A return's taxes below the limit may be paid with it: when it is over, or when the quarter before was below it. A
    // quarter with no tax before says nothing about this one, so the ordinary dates stay.
    private static void WaitForReturn(TaxDepositCalendar calendar, TaxAgency agency, List<TaxLiabilityPeriod> periods, DateOnly today)
    {
        if (agency.WithReturnBelow is not { } limit)
        {
            return;
        }

        decimal? before = null;
        var beforeEnd = default(DateOnly);

        foreach (var group in periods.GroupBy(period => calendar.Period(agency, ReturnSchedule(agency), period.PeriodEnd)).OrderBy(group => group.Key.Start).ToList())
        {
            var total = group.Sum(period => period.Owed);
            var small = (today > group.Key.End && total < limit)
                || (!agency.YearlyReturn && before is > 0 && before < limit && beforeEnd.AddDays(1) == group.Key.Start);

            if (small && !group.Any(period => period.Reason == TaxDueReason.NextDay))
            {
                foreach (var period in group)
                {
                    period.DueDate = group.Key.Due;
                    period.Reason = TaxDueReason.WithReturn;
                }
            }

            before = total;
            beforeEnd = group.Key.End;
        }
    }

    // Quarters whose taxes, with those carried to them, are at most the limit wait for a later one of the year.
    private static void Carry(TaxDepositCalendar calendar, TaxAgency agency, List<TaxLiabilityPeriod> periods, DateOnly today)
    {
        if (agency.CarriedUpTo is not { } limit)
        {
            return;
        }

        foreach (var year in periods.GroupBy(period => period.PeriodStart.Year))
        {
            var waiting = new List<TaxLiabilityPeriod>();

            foreach (var period in year.OrderBy(period => period.PeriodStart))
            {
                waiting.Add(period);

                if (waiting.Sum(quarter => quarter.Owed) > limit)
                {
                    Postpone(waiting, period.DueDate);
                    waiting.Clear();
                }
            }

            if (waiting.Count > 0)
            {
                // Still open: the quarter that runs now may bring it over the limit. After the year it goes with the return.
                var day = today.Year > year.Key
                    ? new DateOnly(year.Key, 12, 31)
                    : today > waiting[waiting.Count - 1].PeriodEnd ? today : waiting[waiting.Count - 1].PeriodEnd;

                Postpone(waiting, calendar.Period(agency, DepositSchedules.Quarterly, day).Due);
            }
        }

        static void Postpone(List<TaxLiabilityPeriod> quarters, DateOnly due)
        {
            foreach (var quarter in quarters.Where(quarter => quarter.DueDate != due))
            {
                quarter.DueDate = due;
                quarter.Reason = TaxDueReason.Carried;
            }
        }
    }

    private static string ReturnSchedule(TaxAgency agency)
        => agency.YearlyReturn ? DepositSchedules.Annual : DepositSchedules.Quarterly;

    private static TaxDepositRule RuleOf(TaxAgency agency, string schedule)
        => schedule is null ? null : agency.Schedules.TryGetValue(schedule, out var rule) ? rule : null;
}
