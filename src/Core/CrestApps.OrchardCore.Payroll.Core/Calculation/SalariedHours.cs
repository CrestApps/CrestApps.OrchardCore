using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;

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
    /// leave are paid and not worked, and leave paid out instead of taken is no time at all. Overtime comes on top of the
    /// contract. An amount of a salaried person on a run that pays no salaries has the hours recorded with it alone.
    /// </summary>
    /// <param name="context">The calculation, with its earnings.</param>
    /// <returns>
    /// The hours, none when the lines have them all; or <see langword="null"/> when they aren't known: a pay without a
    /// salary, or an amount of one with no hours recorded.
    /// </returns>
    public static IReadOnlyList<(string Site, decimal Hours, decimal Worked)> Find(PayCalculationContext context)
    {
        if (context.SalariedHours is { } recorded)
        {
            return [.. recorded.Select(part => (part.SiteTeamId, part.Hours, part.Worked))];
        }

        var salaried = IsSalaried(context);
        var unpriced = UnpricedOf(context).ToList();

        if (!salaried && (unpriced.Count == 0 || context.Pay?.PayBasis != StaffPayBasis.Salary))
        {
            return null;
        }

        var hours = new List<(string Site, decimal Hours, decimal Worked)>();
        var logged = context.Lines
            .Where(line => line.Type == PayLineType.Earning && line.Hours is > 0 && string.IsNullOrEmpty(line.RetroFor) && !IsPaidOut(line) && context.Code(line.PayCodeId) is { PremiumPerHour: not > 0 } code && !IsOvertime(code))
            .Sum(line => line.Hours.Value);

        foreach (var (input, code) in unpriced.Where(pair => pair.Input.Hours != 0))
        {
            hours.Add((input.Allocation?.SiteTeamId, input.Hours.Value, code.GetPayrollSettings().CountsAsHoursWorked ? input.Hours.Value : 0m));
            logged += IsOvertime(code) ? 0 : input.Hours.Value;
        }

        var unlogged = salaried ? ContractedOf(context) - logged : 0;

        if (unlogged > 0)
        {
            hours.Add((null, unlogged, unlogged));
        }

        return hours;
    }

    /// <summary>
    /// Gets the salaried hours a statement has, or <see langword="null"/> when it has none on record: a statement without a
    /// salary, or one made before they were kept.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The hours by site.</returns>
    public static IReadOnlyList<PaySiteHours> On(PayStatement statement)
    {
        if (statement.SalariedHours is not { } hours)
        {
            return null;
        }

        var sites = statement.SalariedHoursAtSites ?? [];
        var own = new PaySiteHours
        {
            Hours = hours - sites.Sum(site => site.Hours),
            Worked = (statement.SalariedHoursWorked ?? 0) - sites.Sum(site => site.Worked),
        };

        return own.Hours == 0 ? [.. sites] : [.. sites, own];
    }

    /// <summary>
    /// Writes a calculation's salaried hours on its statement.
    /// </summary>
    /// <param name="context">The finished calculation.</param>
    /// <param name="statement">The statement.</param>
    public static void Write(PayCalculationContext context, PayStatement statement)
    {
        var hours = Find(context);

        statement.SalariedHours = hours?.Sum(part => part.Hours);
        statement.SalariedHoursWorked = hours?.Sum(part => part.Worked);
        statement.SalariedHoursAtSites = [.. (hours ?? [])
            .Where(part => !string.IsNullOrEmpty(part.Site))
            .GroupBy(part => part.Site, StringComparer.Ordinal)
            .Select(site => new PaySiteHours { SiteTeamId = site.Key, Hours = site.Sum(part => part.Hours), Worked = site.Sum(part => part.Worked) })];
    }

    /// <summary>
    /// Takes a statement's salaried hours back on the statement that reverses it.
    /// </summary>
    /// <param name="statement">The voided statement.</param>
    /// <param name="reversal">The reversing one.</param>
    public static void Reverse(PayStatement statement, PayStatement reversal)
    {
        reversal.SalariedHours = -statement.SalariedHours;
        reversal.SalariedHoursWorked = -statement.SalariedHoursWorked;
        reversal.SalariedHoursAtSites = [.. (statement.SalariedHoursAtSites ?? []).Select(site => new PaySiteHours { SiteTeamId = site.SiteTeamId, Hours = -site.Hours, Worked = -site.Worked })];
    }

    /// <summary>
    /// Gets whether a line pays leave out instead of taking it: its hours are what it pays for, not time.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsPaidOut(PayStatementLine line)
        => (line.Sources ?? []).Any(source => source.SourceKind == PayrollConstants.TimeOffPayoutSourceKind);

    /// <summary>
    /// Gets whether the salary of the pay covers hours that have no rate of their own: leave taken and regular hours are
    /// part of it; overtime, premiums, holiday or weekend hours and leave paid out instead of taken aren't.
    /// </summary>
    /// <param name="context">The calculation, with its salary.</param>
    /// <param name="input">The hours.</param>
    /// <param name="code">Their pay code.</param>
    /// <returns>Whether it does.</returns>
    public static bool ArePaidBySalary(PayCalculationContext context, PayInput input, PayCode code)
        => IsPartOfSalary(input, code) && IsSalaried(context);

    /// <summary>
    /// Lists hours the salary pays, such as leave, on the statement, with nothing on top of the salary.
    /// </summary>
    /// <param name="context">The calculation.</param>
    /// <param name="input">The hours.</param>
    /// <param name="code">Their pay code.</param>
    public static void AddLine(PayCalculationContext context, PayInput input, PayCode code)
    {
        var line = context.Lines.FirstOrDefault(candidate => candidate.Type == PayLineType.Memo && candidate.PayCodeId == code.ItemId);

        if (line is null)
        {
            line = new PayStatementLine { Type = PayLineType.Memo, PayCodeId = code.ItemId, Description = code.Name, Hours = 0 };
            context.Lines.Add(line);
        }

        line.Hours += input.Hours;
        line.Sources.Add(new PayInputReference(input.SourceKind, input.SourceId));
    }

    /// <summary>
    /// Keeps a record payroll takes as a whole, such as a timesheet, from being marked as paid while some of its hours are
    /// unpaid: the lines that pay nothing for its other hours, or list its unpaid time, don't take it. A line that pays some of them does, so they
    /// aren't paid twice.
    /// </summary>
    /// <param name="context">The calculation, with its lines.</param>
    /// <param name="unpaid">The records with hours nothing pays.</param>
    public static void KeepOffered(PayCalculationContext context, IReadOnlySet<PayInputReference> unpaid)
    {
        foreach (var line in context.Lines.Where(line => line.Amount == 0 && (line.Type == PayLineType.Memo || context.Code(line.PayCodeId)?.Kind == PayCodeKinds.Unpaid)))
        {
            line.Sources = [.. line.Sources.Where(source => !unpaid.Contains(source))];
        }
    }

    /// <summary>
    /// Gets whether an amount on a pay without a salary says what hours with no rate of their own are for: regular hours
    /// or leave entered with a salary, a bonus or a commission, for the taxes that go by the hour. Overtime and premiums
    /// are pay of their own, and an expense paid back or tips pay for no hours.
    /// </summary>
    /// <param name="context">The calculation.</param>
    /// <param name="input">The hours.</param>
    /// <param name="code">Their pay code.</param>
    /// <returns>Whether it does.</returns>
    public static bool ArePaidByAmount(PayCalculationContext context, PayInput input, PayCode code)
        => IsPartOfSalary(input, code)
            && (context.GrossUp is not null || context.Inputs.Any(other => other.Amount is > 0 && context.Code(other.PayCodeId) is
            {
                Class: PayCodeClass.Earning,
                Kind: PayCodeKinds.Salary or PayCodeKinds.Regular or PayCodeKinds.PaidTimeOff or PayCodeKinds.Bonus or PayCodeKinds.Commission,
            }));

    private static bool IsPartOfSalary(PayInput input, PayCode code)
        => code is { Class: PayCodeClass.Earning, Kind: PayCodeKinds.Regular or PayCodeKinds.PaidTimeOff, Multiplier: <= 1 }
            && input.SourceKind != PayrollConstants.TimeOffPayoutSourceKind;

    // Whether the pay has the salary of its period. An amount with a salary code on a run that pays no salaries, entered or
    // grossed up, such as a missed part of one, is for no more hours.
    private static bool IsSalaried(PayCalculationContext context)
        => context.IncludeSalary && context.Lines.Any(line => line.Type == PayLineType.Earning && line.Amount > 0 && string.IsNullOrEmpty(line.RetroFor)
            && context.Code(line.PayCodeId)?.Kind == PayCodeKinds.Salary);

    // The salary pays them, so they have no line.
    private static IEnumerable<(PayInput Input, PayCode Code)> UnpricedOf(PayCalculationContext context)
        => context.Inputs
            .Where(input => input.TaxAdjustment is null && input.Hours is >= 0 && input.SourceKind != PayrollConstants.TimeOffPayoutSourceKind)
            .Select(input => (Input: input, Code: context.Code(input.PayCodeId)))
            .Where(pair => pair.Code is { Class: PayCodeClass.Earning, PremiumPerHour: not > 0 }
                && PayInputAmount.Of(pair.Input, pair.Code, pair.Input.Rate ?? context.Pay?.RateOn(pair.Input.Date ?? context.PeriodEnd)) is null);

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
