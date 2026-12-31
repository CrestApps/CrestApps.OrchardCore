using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Calculation;

/// <summary>
/// The hours a salary pays for. They have no line of their own, and taxes on hours and the files that report hours need
/// them.
/// </summary>
internal static class SalariedHours
{
    // The week of a salaried person whose contract names no hours.
    private const decimal FullTimeHoursPerWeek = 40m;

    /// <summary>
    /// Lists the hours of a calculated pay that has a salary and that no line has: those recorded without a rate, where
    /// they were recorded, then the rest of the person's contract (a full week without one) at their own site. Hours of
    /// leave are paid and not worked. Overtime comes on top of the contract.
    /// </summary>
    /// <param name="context">The calculation, with its earnings.</param>
    /// <returns>The hours; none for a pay without a salary.</returns>
    public static IReadOnlyList<(string Site, decimal Hours, decimal Worked)> Of(PayCalculationContext context)
    {
        if (!IsSalaried(context))
        {
            return [];
        }

        var hours = new List<(string Site, decimal Hours, decimal Worked)>();
        var logged = context.Lines
            .Where(line => line.Type == PayLineType.Earning && line.Hours is > 0 && string.IsNullOrEmpty(line.RetroFor) && context.Code(line.PayCodeId) is { PremiumPerHour: not > 0 } code && !IsOvertime(code))
            .Sum(line => line.Hours.Value);

        foreach (var (input, code) in UnpricedOf(context))
        {
            hours.Add((input.Allocation?.SiteTeamId, input.Hours.Value, code.GetPayrollSettings().CountsAsHoursWorked ? input.Hours.Value : 0m));
            logged += IsOvertime(code) ? 0 : input.Hours.Value;
        }

        var unlogged = ContractedOf(context) - logged;

        if (unlogged > 0)
        {
            hours.Add((null, unlogged, unlogged));
        }

        return hours;
    }

    // The salary pays them, so they have no line.
    private static IEnumerable<(PayInput Input, PayCode Code)> UnpricedOf(PayCalculationContext context)
        => context.Inputs
            .Where(input => input.TaxAdjustment is null && input.Hours is > 0)
            .Select(input => (Input: input, Code: context.Code(input.PayCodeId)))
            .Where(pair => pair.Code is { Class: PayCodeClass.Earning, PremiumPerHour: not > 0 }
                && PayInputAmount.Of(pair.Input, pair.Code, pair.Input.Rate ?? context.Pay?.RateOn(pair.Input.Date ?? context.PeriodEnd)) is null);

    // Whether the pay has the salary of its period.
    private static bool IsSalaried(PayCalculationContext context)
        => context.Lines.Any(line => line.Type == PayLineType.Earning && line.Amount > 0 && string.IsNullOrEmpty(line.RetroFor) && context.Code(line.PayCodeId)?.Kind == PayCodeKinds.Salary);

    private static bool IsOvertime(PayCode code)
        => code.Kind is PayCodeKinds.Overtime or PayCodeKinds.DoubleTime;

    // The contract's hours of the period, for the working days the person was employed.
    private static decimal ContractedOf(PayCalculationContext context)
    {
        var periods = context.SalaryPeriods ?? PayCalculator.PeriodsPerYear(context.Schedule?.Frequency ?? PayFrequency.Biweekly);
        var hours = (context.ContractedHoursPerWeek ?? FullTimeHoursPerWeek) * 52m / Math.Max(1, periods);
        var days = EarningsPayCalculationStep.CountedDays(context.PeriodStart, context.PeriodEnd, PayCodeProrationRule.WorkingDays).ToList();

        if (days.Count == 0)
        {
            return hours;
        }

        var employed = days.Count(day => (context.HireDate is not { } hired || day >= hired) && (context.TerminationDate is not { } left || day <= left));

        return Math.Round(hours * employed / days.Count, 2, MidpointRounding.AwayFromZero);
    }
}
