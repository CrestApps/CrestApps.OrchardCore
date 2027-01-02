using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// The sums over pay statements that tax forms are worked out from, whatever the country.
/// </summary>
public static class PayrollFilingSums
{
    /// <summary>The number of days after a period in which a pay period with the 12th of its last month can still be paid.</summary>
    public const int DaysAfter = 45;

    /// <summary>
    /// Gets the statements without those voided and their reversals, which cancel out. One whose other half is not among
    /// them, such as a reversal in a later quarter, stays.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>The statements left.</returns>
    public static IReadOnlyList<PayStatement> WithoutVoided(IEnumerable<PayStatement> statements)
    {
        ArgumentNullException.ThrowIfNull(statements);

        var all = statements.ToList();
        var voided = all.Where(statement => statement.VoidOf is not null).Select(statement => statement.VoidOf).ToHashSet(StringComparer.Ordinal);
        var cancelled = all.Where(statement => voided.Contains(statement.ItemId)).Select(statement => statement.ItemId).ToHashSet(StringComparer.Ordinal);

        return [.. all.Where(statement => !cancelled.Contains(statement.ItemId) && (statement.VoidOf is null || !cancelled.Contains(statement.VoidOf)))];
    }

    /// <summary>Gets the wages of a tax category of statements, from their pay code lines.</summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="category">The tax category, such as IncomeTax.</param>
    /// <param name="stateRules">The pay that states count differently, for a category with a jurisdiction.</param>
    /// <returns>The wages.</returns>
    public static decimal Wages(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, string category, IReadOnlyCollection<PayCodeStateRule> stateRules = null)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        return statements.Sum(statement =>
        {
            // A reversal's lines are the opposite of the statement it voids: worked out as that statement, then taken off.
            var sign = statement.VoidOf is null ? 1 : -1;

            return sign * PayCodeTaxMatrix.WagesFor(category, statement.Lines
                .Where(line => line.Type != PayLineType.Tax && line.PayCodeId is not null && codes.ContainsKey(line.PayCodeId))
                .Select(line => new PayCodeAmount(codes[line.PayCodeId], sign * line.Amount)), [.. (stateRules ?? []).Where(rule => rule.AppliesOn(statement.PayDate))]);
        });
    }

    /// <summary>
    /// Gets the pay of a tax category before any deduction, which the Canadian slips report as employment income.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="category">The tax category, such as IncomeTax.</param>
    /// <param name="stateRules">The pay that states count differently, for a category with a jurisdiction.</param>
    /// <returns>The pay.</returns>
    public static decimal PayBeforeDeductions(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, string category, IReadOnlyCollection<PayCodeStateRule> stateRules = null)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        return statements.Sum(statement => PayCodeTaxMatrix.PayBeforeDeductions(category, statement.Lines
            .Where(line => line.Type != PayLineType.Tax && line.PayCodeId is not null && codes.ContainsKey(line.PayCodeId))
            .Select(line => new PayCodeAmount(codes[line.PayCodeId], line.Amount)), [.. (stateRules ?? []).Where(rule => rule.AppliesOn(statement.PayDate))]));
    }

    /// <summary>
    /// Gets all that was paid to or for people, taxed or not: gross pay, imputed income and employer contributions, with
    /// the reimbursements and memo lines that are wages of a tax category. A voided statement is taken off.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="category">The tax category, such as Unemployment.</param>
    /// <returns>The payments.</returns>
    public static decimal Payments(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, string category)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        return statements.Sum(statement => statement.Gross + statement.Lines.Sum(line => line.Type switch
        {
            PayLineType.ImputedIncome or PayLineType.EmployerContribution => line.Amount,
            PayLineType.Reimbursement or PayLineType.Memo when codes.GetValueOrDefault(line.PayCodeId ?? string.Empty)?.TreatmentFor(category) == PayCodeTaxTreatment.Taxed => line.Amount,
            _ => 0m,
        }));
    }

    /// <summary>
    /// Gets the amount of the taxes whose codes match any of the patterns, such as US-FIT or CA-*-PIT, with what the employer
    /// paid of an employee's tax in their place.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="patterns">The tax codes; * matches any characters.</param>
    /// <returns>The amount.</returns>
    public static decimal Tax(IEnumerable<PayStatement> statements, params string[] patterns)
        => TaxLines(statements, patterns, withPaid: true).Sum(line => line.Amount);

    /// <summary>Gets the wages the taxes whose codes match any of the patterns were worked out on.</summary>
    /// <param name="statements">The statements.</param>
    /// <param name="patterns">The tax codes; * matches any characters.</param>
    /// <returns>The wages.</returns>
    public static decimal Taxable(IEnumerable<PayStatement> statements, params string[] patterns)
        => TaxLines(statements, patterns).Sum(line => line.TaxableWages ?? 0);

    /// <summary>
    /// Gets the wages the taxes whose codes match any of the patterns apply to, those above a wage base included.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="patterns">The tax codes; * matches any characters.</param>
    /// <returns>The wages.</returns>
    public static decimal Subject(IEnumerable<PayStatement> statements, params string[] patterns)
        => TaxLines(statements, patterns).Sum(line => line.SubjectWages ?? line.TaxableWages ?? 0);

    /// <summary>Gets the statements paid in a month.</summary>
    /// <param name="statements">The statements.</param>
    /// <param name="month">A day of the month.</param>
    /// <returns>The statements.</returns>
    public static IEnumerable<PayStatement> PaidIn(IEnumerable<PayStatement> statements, DateOnly month)
    {
        ArgumentNullException.ThrowIfNull(statements);

        return statements.Where(statement => statement.PayDate.Year == month.Year && statement.PayDate.Month == month.Month);
    }

    /// <summary>Gets the statements with a tax line whose code matches any of the patterns.</summary>
    /// <param name="statements">The statements.</param>
    /// <param name="patterns">The tax codes; * matches any characters.</param>
    /// <returns>The statements.</returns>
    public static IReadOnlyList<PayStatement> WithTax(IEnumerable<PayStatement> statements, params string[] patterns)
    {
        ArgumentNullException.ThrowIfNull(statements);

        return [.. statements.Where(statement => HasTax([statement], patterns))];
    }

    /// <summary>
    /// Gets the hours of the earnings, each once, and those a salary paid for: an overtime premium has none, and pay for an
    /// earlier period repeats them. Leave paid out instead of taken is no hours, such as for Washington (WAC 192-310-040).
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <returns>The hours, or <see langword="null"/> when no earning has any.</returns>
    public static decimal? Hours(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        var all = statements.ToList();
        var lines = all
            .SelectMany(statement => statement.Lines)
            .Where(line => line.Type == PayLineType.Earning && line.Hours is not null && string.IsNullOrEmpty(line.RetroFor) && codes.GetValueOrDefault(line.PayCodeId ?? string.Empty) is not { PremiumPerHour: > 0 })
            .ToList();

        return lines.Count == 0 && all.TrueForAll(statement => statement.SalariedHours is null)
            ? null
            : lines.Where(line => !SalariedHours.IsPaidOut(line)).Sum(line => line.Hours.Value) + all.Sum(statement => statement.SalariedHours ?? 0);
    }

    /// <summary>
    /// Gets the hours worked: those of the earnings whose pay codes count as hours worked, and those a salary paid for,
    /// both without leave. Hours of a pay code that is gone count as worked.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <returns>The hours.</returns>
    public static decimal HoursWorked(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        return statements.Sum(statement => (statement.SalariedHoursWorked ?? 0) + statement.Lines
            .Where(line => line.Type == PayLineType.Earning && line.Hours is not null && string.IsNullOrEmpty(line.RetroFor) && !SalariedHours.IsPaidOut(line)
                && (codes.GetValueOrDefault(line.PayCodeId ?? string.Empty) is not { } code || code.GetPayrollSettings().CountsAsHoursWorked))
            .Sum(line => line.Hours.Value));
    }

    /// <summary>Gets whether the statements have a tax line whose code matches any of the patterns.</summary>
    /// <param name="statements">The statements.</param>
    /// <param name="patterns">The tax codes; * matches any characters.</param>
    /// <returns>Whether they have.</returns>
    public static bool HasTax(IEnumerable<PayStatement> statements, params string[] patterns)
        => TaxLines(statements, patterns).Any();

    /// <summary>Gets the earnings and imputed income of pay codes of some kinds, such as Tips.</summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="kinds">The kinds.</param>
    /// <returns>The amount.</returns>
    public static decimal OfKind(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, params string[] kinds)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        return statements.SelectMany(statement => statement.Lines)
            .Where(line => line.Type is PayLineType.Earning or PayLineType.ImputedIncome
                && line.PayCodeId is not null
                && codes.TryGetValue(line.PayCodeId, out var code)
                && kinds.Contains(code.Kind, StringComparer.OrdinalIgnoreCase))
            .Sum(line => line.Amount);
    }

    /// <summary>
    /// Gets the amounts of the lines whose pay code reports to a form box (Pay Codes, Form boxes). A reversal's lines are
    /// negative, so a voided amount cancels.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="formBox">The form box's stored name, such as W2:12D.</param>
    /// <returns>The amount.</returns>
    public static decimal ReportedTo(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, string formBox)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        return statements.SelectMany(statement => statement.Lines)
            .Where(line => line.PayCodeId is not null
                && codes.TryGetValue(line.PayCodeId, out var code)
                && code.GetPayrollSettings().FormBoxes.Contains(formBox, StringComparer.OrdinalIgnoreCase))
            .Sum(line => line.Amount);
    }

    /// <summary>
    /// Gets the deposits made to a jurisdiction, of one group of taxes or of all. A deposit to an agency of its own (such
    /// as a state's paid leave division) counts only under that agency's code.
    /// </summary>
    /// <param name="deposits">The deposits.</param>
    /// <param name="jurisdiction">The jurisdiction, such as US.</param>
    /// <param name="group">The group, or <see langword="null"/> for all.</param>
    /// <returns>The amount.</returns>
    public static decimal Deposited(IEnumerable<TaxDeposit> deposits, string jurisdiction, string group = null)
    {
        ArgumentNullException.ThrowIfNull(deposits);

        return deposits
            .Where(deposit => string.Equals(string.IsNullOrEmpty(deposit.Agency) ? deposit.Jurisdiction : deposit.Agency, jurisdiction, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrEmpty(group) || string.Equals(deposit.Group, group, StringComparison.OrdinalIgnoreCase)))
            .Sum(deposit => deposit.Amount);
    }

    /// <summary>
    /// Gets the number of people paid for a pay period that includes a day of the last month of the period, such as the
    /// 12th for Form 941 box 1.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="to">The last day of the filing's period.</param>
    /// <param name="day">The day of the month.</param>
    /// <returns>The number of people.</returns>
    public static int Headcount(IEnumerable<PayStatement> statements, DateOnly to, int day)
    {
        ArgumentNullException.ThrowIfNull(statements);

        var on = new DateOnly(to.Year, to.Month, Math.Clamp(day, 1, DateTime.DaysInMonth(to.Year, to.Month)));

        return statements
            .Where(statement => statement.VoidOf is null && statement.PeriodStart <= on && statement.PeriodEnd >= on && statement.Gross > 0)
            .Select(statement => statement.StaffMemberId)
            .Distinct(StringComparer.Ordinal)
            .Count();
    }

    /// <summary>
    /// Gets the jurisdiction one level under a parent that statements paid tax in, such as CA-ON under CA, from their
    /// tax lines: the last one wins.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="parent">The parent jurisdiction, such as CA.</param>
    /// <returns>The jurisdiction, in capitals, or <see langword="null"/>.</returns>
    public static string JurisdictionUnder(IEnumerable<PayStatement> statements, string parent)
    {
        ArgumentNullException.ThrowIfNull(statements);

        if (string.IsNullOrEmpty(parent))
        {
            return null;
        }

        var prefix = parent + "-";

        return statements.SelectMany(statement => statement.Lines)
            .Where(line => line.Type == PayLineType.Tax
                && line.Jurisdiction is { } jurisdiction
                && jurisdiction.Length > prefix.Length
                && jurisdiction.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && jurisdiction.IndexOf('-', prefix.Length) < 0)
            .Select(line => line.Jurisdiction.ToUpperInvariant())
            .LastOrDefault();
    }

    /// <summary>
    /// Splits a person's statements by the jurisdiction under a parent they paid tax in, such as the province of
    /// employment for a T4 slip each. A statement with no such jurisdiction of its own (one with no provincial tax line,
    /// say) counts with the latest jurisdiction before it, else the first one after it.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="parent">The parent jurisdiction, such as CA.</param>
    /// <returns>The statements of each jurisdiction, in the order the person was paid there.</returns>
    public static IReadOnlyList<(string Jurisdiction, IReadOnlyList<PayStatement> Statements)> ByJurisdictionUnder(IReadOnlyList<PayStatement> statements, string parent)
    {
        ArgumentNullException.ThrowIfNull(statements);

        var ordered = statements.OrderBy(statement => statement.PayDate).ToList();
        var jurisdictions = ordered.Select(statement => JurisdictionUnder([statement], parent)).ToList();
        var current = jurisdictions.FirstOrDefault(jurisdiction => jurisdiction is not null);
        var groups = new List<(string Jurisdiction, List<PayStatement> Statements)>();

        for (var i = 0; i < ordered.Count; i++)
        {
            current = jurisdictions[i] ?? current;

            var group = groups.FindIndex(candidate => candidate.Jurisdiction == current);

            if (group < 0)
            {
                groups.Add((current, [ordered[i]]));
            }
            else
            {
                groups[group].Statements.Add(ordered[i]);
            }
        }

        return [.. groups.Select(group => (group.Jurisdiction, (IReadOnlyList<PayStatement>)group.Statements))];
    }

    /// <summary>
    /// Gets the state and local amounts of one person's statements of a year (a W-2's boxes 15 to 20): for each
    /// jurisdiction below the country of an income tax the person paid, the wages the tax is on (before any
    /// exemption, and with no tax withheld too) and the tax, the employer's account id from its registration with the jurisdiction (the one for income tax first) and, for a local
    /// jurisdiction, the name printed, the code's part after the region (DETROIT for US-MI-DETROIT) and the place's code
    /// when it has many (SCHOOLDISTRICT 0203); each such place is an amount of its own. States come first,
    /// each followed by its local jurisdictions.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="employer">The employer, for its account ids; or <see langword="null"/>.</param>
    /// <returns>The amounts.</returns>
    public static IReadOnlyList<PayrollFilingJurisdictionAmount> JurisdictionAmounts(IReadOnlyList<PayStatement> statements, Employer employer)
    {
        ArgumentNullException.ThrowIfNull(statements);

        return [.. IncomeTaxesBelowCountry(statements)
            .GroupBy(entry => (Jurisdiction: entry.Line.Jurisdiction.ToUpperInvariant(), LocalCode: LocalCodeOf(entry.Line)))
            .Select(group =>
            {
                var (jurisdiction, localCode) = group.Key;
                var amount = new PayrollFilingJurisdictionAmount
                {
                    Jurisdiction = jurisdiction,
                    LocalCode = localCode,
                    AccountId = IncomeTaxAccountOf(employer, jurisdiction),
                    Wages = IncomeTaxWages(group),
                    Tax = group.Sum(entry => entry.Line.Amount),
                };

                if (amount.IsLocal)
                {
                    amount.Name = string.Join('-', jurisdiction.Split('-').Skip(2)) + (localCode is null ? null : $" {localCode}");
                }
                else
                {
                    amount.Taxes = [.. EmployeeTaxesOf(statements, jurisdiction)];
                }

                return amount;
            })
            .Where(amount => amount.Wages != 0 || amount.Tax != 0)
            .OrderBy(amount => amount.Region, StringComparer.Ordinal)
            .ThenBy(amount => amount.IsLocal)
            .ThenBy(amount => amount.Jurisdiction, StringComparer.Ordinal)
            .ThenBy(amount => amount.LocalCode, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Gets the employer's account for a jurisdiction's income tax: the one registered for it, else one for every tax.
    /// </summary>
    /// <param name="employer">The employer, or <see langword="null"/>.</param>
    /// <param name="jurisdiction">The jurisdiction, such as US-MI.</param>
    /// <returns>The account id, or <see langword="null"/> when there is none.</returns>
    public static string IncomeTaxAccountOf(Employer employer, string jurisdiction)
    {
        var registrations = (employer?.Registrations ?? []).Where(registration => string.Equals(registration.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)).ToList();

        return (registrations.FirstOrDefault(candidate => (candidate.Categories ?? []).Contains(IncomeTaxCategories.IncomeTax, StringComparer.OrdinalIgnoreCase))
            ?? registrations.FirstOrDefault(candidate => candidate.Categories is not { Count: > 0 })
            ?? registrations.FirstOrDefault())?.AccountId;
    }

    /// <summary>
    /// Gets the wages or the income tax of the employee's income tax lines of the jurisdictions below the country, such
    /// as the states' (a W-3's boxes 16 and 17) or the local ones' (18 and 19).
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="local">Whether the local jurisdictions (a county, a city) rather than the regions (a state).</param>
    /// <param name="tax">Whether the tax rather than the wages.</param>
    /// <returns>The amount.</returns>
    public static decimal BelowCountry(IEnumerable<PayStatement> statements, bool local, bool tax)
    {
        ArgumentNullException.ThrowIfNull(statements);

        var entries = IncomeTaxesBelowCountry(statements).Where(entry => (entry.Line.Jurisdiction.Count(character => character == '-') >= 2) == local);

        return tax ? entries.Sum(entry => entry.Line.Amount) : IncomeTaxWages(entries);
    }

    // The place within a local jurisdiction that has many. A state's own tax can have a code too, the county whose rate it
    // adds (Maryland): the state's wages and tax are one amount whatever the county was.
    private static string LocalCodeOf(PayStatementLine line)
        => string.IsNullOrWhiteSpace(line.LocalCode) || line.Jurisdiction.Count(character => character == '-') < 2 ? null : line.LocalCode.Trim();

    // Every tax the person paid a jurisdiction, of any category, such as a state's disability insurance.
    private static IEnumerable<PayrollFilingTaxAmount> EmployeeTaxesOf(IEnumerable<PayStatement> statements, string jurisdiction)
        => statements
            .SelectMany(statement => statement.Lines)
            .Where(line => line.Type == PayLineType.Tax
                && line.Payer == PayLinePayer.Employee
                && !string.IsNullOrEmpty(line.TaxCode)
                && string.Equals(line.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase))
            .GroupBy(line => line.TaxCode.ToUpperInvariant(), StringComparer.Ordinal)
            .OrderBy(taxed => taxed.Key, StringComparer.Ordinal)
            .Select(taxed => new PayrollFilingTaxAmount
            {
                TaxCode = taxed.Key,
                Wages = taxed.Sum(line => line.SubjectWages ?? line.TaxableWages ?? 0),
                Tax = taxed.Sum(line => line.Amount),
            });

    private static IEnumerable<(PayStatement Statement, PayStatementLine Line)> IncomeTaxesBelowCountry(IEnumerable<PayStatement> statements)
        => statements
            .SelectMany(statement => statement.Lines.Select(line => (Statement: statement, Line: line)))
            .Where(entry => entry.Line.Type == PayLineType.Tax
                && entry.Line.Payer == PayLinePayer.Employee
                && string.Equals(entry.Line.TaxCategory, IncomeTaxCategories.IncomeTax, StringComparison.Ordinal)
                && entry.Line.Jurisdiction?.Contains('-', StringComparison.Ordinal) == true);

    // The wages of a jurisdiction on a statement count once, however many taxes it has on them: those of the tax on the
    // most. A line made before the subject wages were kept has only the taxed ones.
    private static decimal IncomeTaxWages(IEnumerable<(PayStatement Statement, PayStatementLine Line)> entries)
        => entries
            .GroupBy(entry => (entry.Statement, Jurisdiction: entry.Line.Jurisdiction.ToUpperInvariant()))
            .Sum(place => place
                .GroupBy(entry => entry.Line.TaxCode, StringComparer.OrdinalIgnoreCase)
                .Select(taxed => taxed.Sum(entry => entry.Line.SubjectWages ?? entry.Line.TaxableWages ?? 0))
                .MaxBy(Math.Abs));

    /// <summary>Gets whether a tax code matches a pattern, ignoring case; * matches any characters.</summary>
    /// <param name="code">The tax code.</param>
    /// <param name="pattern">The pattern.</param>
    /// <returns>Whether it matches.</returns>
    public static bool Matches(string code, string pattern)
    {
        if (code is null || string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        if (!pattern.Contains('*', StringComparison.Ordinal))
        {
            return string.Equals(code, pattern, StringComparison.OrdinalIgnoreCase);
        }

        var parts = pattern.Split('*');
        var position = 0;

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];

            if (part.Length == 0)
            {
                continue;
            }

            if (i == 0)
            {
                if (!code.StartsWith(part, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                position = part.Length;

                continue;
            }

            if (i == parts.Length - 1)
            {
                return code.Length - part.Length >= position && code.EndsWith(part, StringComparison.OrdinalIgnoreCase);
            }

            var found = code.IndexOf(part, position, StringComparison.OrdinalIgnoreCase);

            if (found < 0)
            {
                return false;
            }

            position = found + part.Length;
        }

        return true;
    }

    // The part of an employee's tax the employer paid itself is a line of its own on the same wages: its amount counts with
    // the tax, and its wages never do.
    private static IEnumerable<PayStatementLine> TaxLines(IEnumerable<PayStatement> statements, string[] patterns, bool withPaid = false)
    {
        ArgumentNullException.ThrowIfNull(statements);

        return statements.SelectMany(statement => statement.Lines)
            .Where(line => line.Type == PayLineType.Tax
                && (withPaid || !IncomeTaxPayerValueKinds.IsPaidCode(line.TaxCode))
                && patterns.Any(pattern => Matches(IncomeTaxPayerValueKinds.TaxCodeOf(line.TaxCode), pattern)));
    }
}
