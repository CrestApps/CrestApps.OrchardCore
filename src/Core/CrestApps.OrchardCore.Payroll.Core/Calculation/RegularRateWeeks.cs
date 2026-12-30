using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Calculation;

/// <summary>
/// The hours worked of a pay by overtime week, with the regular rate of each: the pay for the hours at their straight
/// rate and the other pay that counts (premiums, bonuses and commissions of the week, or spread over the period's weeks
/// by hours) divided by the hours worked.
/// </summary>
internal static class RegularRateWeeks
{
    /// <summary>
    /// Works out the weeks of a calculation.
    /// </summary>
    /// <param name="context">The calculation, with a schedule.</param>
    /// <returns>The weeks with hours worked, or none.</returns>
    public static IReadOnlyList<RegularRateWeek> Of(PayCalculationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Schedule is null)
        {
            return [];
        }

        var worked = context.Inputs
            .Select(input => (Input: input, Code: context.Code(input.PayCodeId)))
            .Where(pair => pair.Code is { Class: PayCodeClass.Earning } && pair.Input.Hours is > 0 && pair.Input.Amount is null && pair.Code.GetPayrollSettings().CountsAsHoursWorked)
            .Select(pair => (Week: context.Schedule.WeekOf(pair.Input.Date ?? context.PeriodEnd), Entry: new RegularRateHours(pair.Code, pair.Input.Hours.Value, pair.Input.Rate ?? context.Pay.RateOn(pair.Input.Date ?? context.PeriodEnd) ?? 0)))
            .GroupBy(pair => pair.Week)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Entry).ToList());
        var totalHours = worked.Values.Sum(entries => entries.Sum(entry => entry.Hours));

        // Other pay that counts: dated inputs go to their week; undated ones and pay items are spread by hours.
        var dated = new Dictionary<DateOnly, decimal>();
        var spread = 0m;

        foreach (var input in context.Inputs)
        {
            var code = context.Code(input.PayCodeId);

            if (code is not { Class: PayCodeClass.Earning } || !code.GetPayrollSettings().CountsInRegularRate || (code.GetPayrollSettings().CountsAsHoursWorked && input.Amount is null))
            {
                continue;
            }

            var amount = PayInputAmount.Of(input, code) ?? 0;

            if (input.Date is { } date && worked.ContainsKey(context.Schedule.WeekOf(date)))
            {
                dated[context.Schedule.WeekOf(date)] = dated.GetValueOrDefault(context.Schedule.WeekOf(date)) + amount;
            }
            else
            {
                spread += amount;
            }
        }

        spread += context.Lines
            .Where(line => line.PayItemId is not null && line.Type == PayLineType.Earning && context.Code(line.PayCodeId)?.GetPayrollSettings().CountsInRegularRate == true)
            .Sum(line => line.Amount);

        var weeks = new List<RegularRateWeek>();

        foreach (var (week, entries) in worked)
        {
            var hours = entries.Sum(entry => entry.Hours);
            var straight = entries.Sum(entry => entry.Hours * entry.Rate)
                + dated.GetValueOrDefault(week)
                + (spread * hours / totalHours);

            weeks.Add(new RegularRateWeek(week, hours, straight / hours, entries));
        }

        return weeks;
    }
}

/// <summary>
/// An overtime week of a pay.
/// </summary>
/// <param name="Start">The week's first day.</param>
/// <param name="Hours">The hours worked.</param>
/// <param name="RegularRate">The regular rate.</param>
/// <param name="Entries">The hours, by input.</param>
internal sealed record RegularRateWeek(DateOnly Start, decimal Hours, decimal RegularRate, IReadOnlyList<RegularRateHours> Entries);

/// <summary>
/// Hours worked at a rate.
/// </summary>
/// <param name="Code">The pay code.</param>
/// <param name="Hours">The hours.</param>
/// <param name="Rate">The straight rate an hour, before the code's multiplier.</param>
internal sealed record RegularRateHours(PayCode Code, decimal Hours, decimal Rate);
