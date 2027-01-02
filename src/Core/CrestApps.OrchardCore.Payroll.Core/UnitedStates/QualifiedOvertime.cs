using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Qualified overtime compensation (Form W-2, box 12 code TT): the part of overtime pay above the regular rate that
/// federal law requires, which is half the regular rate for each hour worked over 40 in a week: the federal income tax rule has both figures. Overtime only a state,
/// a contract or the employer's own policy asks for (over 8 hours a day in a week of 40, the second half of double time)
/// is left out.
/// </summary>
public static class QualifiedOvertime
{
    /// <summary>
    /// Reads the hours and the premium from the federal income tax rule in effect on a day.
    /// </summary>
    /// <param name="rules">The income tax rules.</param>
    /// <param name="day">The day.</param>
    /// <returns>The rule, or <see langword="null"/> when no federal rule of the day has both figures.</returns>
    public static QualifiedOvertimeRule RuleOn(IEnumerable<IncomeTaxRule> rules, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(rules);

        return rules
            .Where(rule => string.Equals(rule.Method, UnitedStatesIncomeTax.FormW4Method, StringComparison.OrdinalIgnoreCase) && rule.AppliesOn(day))
            .Select(rule => rule.Parameters.TryGetValue(UnitedStatesIncomeTax.QualifiedOvertimeHours, out var hours) && rule.Parameters.TryGetValue(UnitedStatesIncomeTax.QualifiedOvertimePremium, out var premium)
                ? new QualifiedOvertimeRule(hours, premium)
                : null)
            .FirstOrDefault(rule => rule is not null);
    }

    /// <summary>
    /// Gets whether the federal overtime rule covers a person's pay.
    /// </summary>
    /// <param name="profile">The pay profile.</param>
    /// <returns><see langword="false"/> for a contractor, an exempt person or one the profile says the federal rule leaves out.</returns>
    public static bool Covers(EmployeePayProfile profile)
        => profile is null || (profile.OvertimeStatus != OvertimeStatus.Exempt && profile.WorkerType != PayWorkerType.Contractor && !profile.ExemptFromFederalOvertime);

    /// <summary>
    /// Records on each overtime line of a calculation the part of it that is qualified. A line it can't tell for (an
    /// amount with no hours, the overtime of a person paid a salary, whose hours aren't all entered, or a pay date whose
    /// federal rule has no figures) is left without
    /// one, so the year's W-2 asks a person to look at it.
    /// </summary>
    /// <param name="context">The calculation, after the regular rate steps.</param>
    internal static void Record(PayCalculationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var lines = context.Lines.Where(line => IsOvertime(line, context.Codes) && line.QualifiedOvertime is null).ToList();

        if (lines.Count == 0)
        {
            return;
        }

        if (!Covers(context.Profile))
        {
            lines.ForEach(line => line.QualifiedOvertime = 0);

            return;
        }

        if (context.QualifiedOvertime is not { } rule)
        {
            return;
        }

        foreach (var line in lines.Where(line => !string.IsNullOrEmpty(line.RetroFor)))
        {
            line.QualifiedOvertime = context.History.FirstOrDefault(statement => statement.ItemId == line.RetroFor) is { } earlier
                ? context.Round(PremiumOf(line, context.Codes) * ShareOf([earlier], context.Codes, context.Profile, rule))
                : null;
        }

        if (context.Schedule is null || context.Pay.PayBasis == StaffPayBasis.Salary)
        {
            return;
        }

        var amount = 0m;

        foreach (var week in RegularRateWeeks.Of(context))
        {
            // A week that began in the period before: what was over 40 hours then is on that period's statement.
            var before = week.Start < context.PeriodStart ? HoursBefore(context, week.Start) : 0;
            var overtime = Math.Max(0, before + week.Hours - rule.WeekHours) - Math.Max(0, before - rule.WeekHours);
            var paid = week.Entries
                .Where(entry => entry.Code.Multiplier > 1)
                .Sum(entry => (entry.Code.Multiplier - 1) * Math.Max(entry.Rate, week.RegularRate) * entry.Hours);

            amount += Math.Min(rule.Premium * week.RegularRate * overtime, paid);
        }

        // The hours lines and the premiums on the regular rate, which have no hours; an amount someone entered has a source.
        Spread(context.Round(amount), [.. lines.Where(line => string.IsNullOrEmpty(line.RetroFor) && (line.Hours is not null || line.Sources.Count == 0))], context.Codes, context.Round);
    }

    /// <summary>
    /// Gets the qualified overtime of pay statements. An overtime line made before it was recorded is worked out from the
    /// hours, rate and multiplier of its statement.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <param name="profile">The person's pay profile, or <see langword="null"/>.</param>
    /// <param name="rule">When overtime is qualified, for the lines that recorded nothing, or <see langword="null"/> to count only what was recorded.</param>
    /// <returns>The amount.</returns>
    public static decimal Of(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, EmployeePayProfile profile, QualifiedOvertimeRule rule)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        // A voided statement and its reversal cancel out, whatever is worked out for each.
        return PayrollFilingSums.WithoutVoided(statements).Sum(statement => Of(statement, codes, profile, rule));
    }

    /// <summary>
    /// Gets whether every overtime line of the statements has its qualified part recorded, voided statements aside.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <param name="profile">The person's pay profile, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when nothing was worked out afterwards.</returns>
    public static bool IsRecorded(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, EmployeePayProfile profile)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        return !Covers(profile) || !statements
            .Where(statement => statement.VoidOf is null && string.IsNullOrEmpty(statement.VoidedBy))
            .Any(statement => statement.Lines.Any(line => IsOvertime(line, codes) && line.QualifiedOvertime is null));
    }

    /// <summary>
    /// Gets the share of the overtime premium of earlier statements that is qualified, for pay that raises it later.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <param name="profile">The person's pay profile, or <see langword="null"/>.</param>
    /// <param name="rule">When overtime is qualified, for the lines that recorded nothing, or <see langword="null"/> to count only what was recorded.</param>
    /// <returns>A share from zero to one.</returns>
    internal static decimal ShareOf(IReadOnlyList<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, EmployeePayProfile profile, QualifiedOvertimeRule rule)
    {
        var premium = statements.Sum(statement => statement.Lines.Where(line => IsOvertime(line, codes)).Sum(line => PremiumOf(line, codes)));

        return premium <= 0 ? 0 : Math.Clamp(Of(statements, codes, profile, rule) / premium, 0, 1);
    }

    private static decimal Of(PayStatement statement, IReadOnlyDictionary<string, PayCode> codes, EmployeePayProfile profile, QualifiedOvertimeRule rule)
    {
        var overtime = statement.Lines.Where(line => IsOvertime(line, codes)).ToList();
        var unknown = overtime.Where(line => line.QualifiedOvertime is null).ToList();
        var recorded = overtime.Sum(line => line.QualifiedOvertime ?? 0);

        return unknown.Count == 0 || rule is null || !Covers(profile) ? recorded : recorded + Estimate(statement, unknown, codes, rule);
    }

    // What the federal rule asks for the lines of a statement that recorded none, from its hours and rates: by week when
    // the lines kept their hours by day, or else over the period's weeks together. A reversal gives the same, below zero.
    private static decimal Estimate(PayStatement statement, List<PayStatementLine> unknown, IReadOnlyDictionary<string, PayCode> codes, QualifiedOvertimeRule rule)
    {
        var sign = statement.VoidOf is null ? 1 : -1;
        var worked = statement.Lines
            .Where(line => line.Type == PayLineType.Earning && line.Hours is { } hours && hours != 0 && string.IsNullOrEmpty(line.RetroFor))
            .Select(line => (Line: line, Code: codes.GetValueOrDefault(line.PayCodeId ?? string.Empty)))
            .Where(pair => pair.Code is { PremiumPerHour: not > 0 } && pair.Code.GetPayrollSettings().CountsAsHoursWorked)
            .ToList();
        var hours = worked.Sum(pair => Math.Abs(pair.Line.Hours.Value));

        if (hours <= 0)
        {
            return 0;
        }

        // Older statements kept no week start, and a period normally starts on it.
        decimal overtime;

        if (worked.All(pair => pair.Line.RatedHours is { Count: > 0 } days && days.Sum(day => day.Hours) == pair.Line.Hours))
        {
            overtime = worked
                .SelectMany(pair => pair.Line.RatedHours)
                .GroupBy(day => (day.Date.DayNumber - statement.PeriodStart.DayNumber) / 7)
                .Sum(week => Math.Max(0, week.Sum(day => day.Hours) - rule.WeekHours));
        }
        else
        {
            overtime = Math.Max(0, hours - (rule.WeekHours * Math.Ceiling((statement.PeriodEnd.DayNumber - statement.PeriodStart.DayNumber + 1) / 7m)));
        }

        var other = statement.Lines
            .Where(line => line.Type == PayLineType.Earning && string.IsNullOrEmpty(line.RetroFor) && !worked.Any(pair => ReferenceEquals(pair.Line, line)))
            .Where(line => codes.GetValueOrDefault(line.PayCodeId ?? string.Empty) is { } code && !(code.Multiplier > 1) && code.GetPayrollSettings().CountsInRegularRate)
            .Sum(line => Math.Abs(line.Amount));
        var straight = worked.Sum(pair => Math.Abs(pair.Line.Amount) / (pair.Code.Multiplier > 0 ? pair.Code.Multiplier : 1));
        var paid = unknown.Sum(line => Math.Abs(PremiumOf(line, codes)));

        return sign * Math.Round(Math.Min(rule.Premium * ((straight + other) / hours) * overtime, paid), 2, MidpointRounding.AwayFromZero);
    }

    private static bool IsOvertime(PayStatementLine line, IReadOnlyDictionary<string, PayCode> codes)
        => line.Type == PayLineType.Earning && codes.GetValueOrDefault(line.PayCodeId ?? string.Empty) is { Class: PayCodeClass.Earning, Multiplier: > 1 } code && code.GetPayrollSettings().CountsAsHoursWorked;

    // The part of an overtime line above the straight rate: all of a premium on the regular rate, which has no hours.
    private static decimal PremiumOf(PayStatementLine line, IReadOnlyDictionary<string, PayCode> codes)
        => (line.Hours is null && string.IsNullOrEmpty(line.RetroFor)) || codes.GetValueOrDefault(line.PayCodeId ?? string.Empty) is not { } code
            ? line.Amount
            : line.Amount * (code.Multiplier - 1) / code.Multiplier;

    private static void Spread(decimal amount, List<PayStatementLine> lines, IReadOnlyDictionary<string, PayCode> codes, Func<decimal, decimal> round)
    {
        var total = lines.Sum(line => PremiumOf(line, codes));
        var left = Math.Min(amount, round(total));

        for (var index = 0; index < lines.Count; index++)
        {
            var share = index == lines.Count - 1 || total <= 0 ? left : Math.Min(left, round(amount * PremiumOf(lines[index], codes) / total));

            lines[index].QualifiedOvertime = share;
            left -= share;
        }
    }

    // The hours worked of a week on the statements of the periods before this one, by the day they kept.
    private static decimal HoursBefore(PayCalculationContext context, DateOnly week)
        => context.History
            .Where(statement => statement.VoidOf is null && string.IsNullOrEmpty(statement.VoidedBy))
            .SelectMany(statement => statement.Lines)
            .Where(line => line.Type == PayLineType.Earning && string.IsNullOrEmpty(line.RetroFor) && context.Code(line.PayCodeId)?.GetPayrollSettings().CountsAsHoursWorked == true)
            .SelectMany(line => line.RatedHours ?? [])
            .Where(day => day.Date >= week && day.Date < context.PeriodStart)
            .Sum(day => day.Hours);
}
