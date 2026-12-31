using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// Works out what a state's wage file reports of a person for a quarter, from their final pay statements.
/// </summary>
public static class StateWageSums
{
    /// <summary>The number of days after a quarter in which a pay period with the 12th of its last month can still be paid.</summary>
    public const int DaysAfter = PayrollFilingSums.DaysAfter;

    private const string California = "US-CA";
    private const string PaidLeave = "US-WA-PFML";
    private const string LongTermCare = "US-WA-LTC";

    // The city taxes a state's file has a place for.
    private static readonly string[] _cities = ["US-NY-NYC", "US-NY-YON"];

    /// <summary>
    /// Works out a person's amounts.
    /// </summary>
    /// <param name="layout">The file.</param>
    /// <param name="statements">The person's final statements of the employer, reversals included, paid from the first day of the year to <see cref="DaysAfter"/> days after the quarter.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <param name="employer">The employer, or <see langword="null"/>.</param>
    /// <param name="profile">The pay profile, or <see langword="null"/>.</param>
    /// <param name="year">The year.</param>
    /// <param name="quarter">The quarter, 1 to 4.</param>
    /// <returns>The person without their name and numbers, or <see langword="null"/> when the state has nothing of them in the quarter.</returns>
    public static StateWagePerson Of(StateWageFileLayout layout, IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, Employer employer, EmployeePayProfile profile, int year, int quarter)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        var state = layout.State;
        var from = new DateOnly(year, (quarter * 3) - 2, 1);
        var to = from.AddMonths(3).AddDays(-1);
        var all = PayrollFilingSums.WithoutVoided(statements);
        var ofQuarter = all.Where(statement => statement.PayDate >= from && statement.PayDate <= to).ToList();
        var here = ofQuarter.SelectMany(statement => statement.Lines).Where(line => line.Type == PayLineType.Tax && IsIn(line, state)).ToList();

        if (here.Count == 0)
        {
            return null;
        }

        var paidLeave = string.Equals(layout.Id, PaidLeave, StringComparison.OrdinalIgnoreCase);
        var (wages, taxable) = paidLeave ? PaidLeaveWages(ofQuarter, codes) : UnemploymentWages(ofQuarter, state);
        var incomeTax = PayrollFilingSums.JurisdictionAmounts(ofQuarter, null).FirstOrDefault(amount => string.Equals(amount.Jurisdiction, state, StringComparison.OrdinalIgnoreCase));
        var insured = paidLeave ? CoveredByPaidLeave(all) : PayrollFilingSums.WithTax(all, UnemploymentCodes(state));
        var elsewhere = Elsewhere(ofQuarter, state);
        var elsewhereOfYear = Elsewhere(all.Where(statement => statement.PayDate.Year == year && statement.PayDate <= to), state);

        return new StateWagePerson
        {
            Wages = wages,
            TaxableWages = taxable,
            Hours = PayrollFilingSums.Hours(paidLeave ? CoveredByPaidLeave(ofQuarter) : PayrollFilingSums.WithTax(ofQuarter, UnemploymentCodes(state)), codes),
            Month1 = Worked(insured, from),
            Month2 = Worked(insured, from.AddMonths(1)),
            Month3 = Worked(insured, from.AddMonths(2)),
            IncomeTaxWages = incomeTax?.Wages ?? 0,
            IncomeTaxWithheld = incomeTax?.Tax ?? 0,
            CityTaxes = _cities.Where(city => IsUnder(city, state)).ToDictionary(city => city, city => PayrollFilingSums.Tax(ofQuarter, city + "-*"), StringComparer.OrdinalIgnoreCase),
            FederalWages = PayrollFilingSums.Wages(ofQuarter, codes, IncomeTaxCategories.IncomeTax),
            WagePlanCode = state == California ? WagePlanCode(here, employer, profile, to) : null,
            CareExempt = IsExempt(profile, LongTermCare),
            OtherStates = elsewhere.States,
            OtherWages = elsewhere.Wages,
            OtherStatesOfYear = elsewhereOfYear.States,
            OtherWagesOfYear = elsewhereOfYear.Wages,
            OtherTaxableWagesOfYear = elsewhereOfYear.Taxable,
        };
    }

    // The taxes whose wages a state's file reports. The hours it reports are those of the same pay: another state's file has
    // the hours of the pay it insures.
    private static string[] UnemploymentCodes(string state)
        => state == California ? [state + "-SUI", state + "-SDI"] : [state + "-SUI"];

    private static IReadOnlyList<PayStatement> CoveredByPaidLeave(IEnumerable<PayStatement> statements)
        => PayrollFilingSums.WithTax(statements, PaidLeave + "-*");

    // California reports the wages subject to unemployment or to disability insurance: on a statement, whichever is more.
    private static (decimal Wages, decimal Taxable) UnemploymentWages(List<PayStatement> statements, string state)
    {
        var codes = UnemploymentCodes(state);

        return (
            statements.Sum(statement => codes.Select(code => PayrollFilingSums.Subject([statement], code)).MaxBy(Math.Abs)),
            PayrollFilingSums.Taxable(statements, state + "-SUI"));
    }

    // Washington's paid leave wages are those before the wage base, without tips.
    private static (decimal Wages, decimal Taxable) PaidLeaveWages(List<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes)
    {
        var covered = CoveredByPaidLeave(statements);
        var wages = covered.Sum(statement => new[] { PayrollFilingSums.Subject([statement], PaidLeave + "-EE"), PayrollFilingSums.Subject([statement], PaidLeave + "-ER") }.MaxBy(Math.Abs));

        return (wages - PayrollFilingSums.OfKind(covered, codes, PayCodeKinds.Tips), PayrollFilingSums.Taxable(covered, PaidLeave + "-EE"));
    }

    // Paid for the pay period with the 12th of the month, whenever the pay day was: with pay the state's program covers, as
    // someone who moved is another state's in the other months.
    private static bool Worked(IReadOnlyList<PayStatement> statements, DateOnly month)
        => PayrollFilingSums.Headcount(statements, month, 12) > 0;

    private static (IReadOnlyList<string> States, decimal Wages, decimal Taxable) Elsewhere(IEnumerable<PayStatement> statements, string state)
    {
        var lines = statements
            .SelectMany(statement => statement.Lines)
            .Where(line => line.Type == PayLineType.Tax
                && line.Jurisdiction is { Length: 5 } other
                && other.StartsWith("US-", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(other, state, StringComparison.OrdinalIgnoreCase)
                && string.Equals(line.TaxCode, other + "-SUI", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var states = lines
            .GroupBy(line => line.Jurisdiction.ToUpperInvariant(), StringComparer.Ordinal)
            .Where(group => group.Sum(line => line.SubjectWages ?? line.TaxableWages ?? 0) != 0)
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .ToList();

        return (states, lines.Sum(line => line.SubjectWages ?? line.TaxableWages ?? 0), lines.Sum(line => line.TaxableWages ?? 0));
    }

    // The table of wage plan codes in California's guide (DE 8300, appendix G). Unemployment insurance alone is R for a
    // person exempt from disability insurance; the other reason, A, is the account's own and nothing here tells it.
    private static string WagePlanCode(List<PayStatementLine> lines, Employer employer, EmployeePayProfile profile, DateOnly day)
    {
        const string disability = California + "-SDI";

        bool Has(string code)
            => lines.Any(line => string.Equals(line.TaxCode, code, StringComparison.OrdinalIgnoreCase) && (line.SubjectWages ?? line.TaxableWages ?? 0) != 0);

        var unemployment = Has(California + "-SUI");
        var voluntary = (employer?.PrivatePlans ?? []).Any(plan => string.Equals(plan.Program, disability, StringComparison.OrdinalIgnoreCase) && plan.EffectiveFrom <= day && (plan.EffectiveTo is null || plan.EffectiveTo >= day));

        return (unemployment, Has(disability)) switch
        {
            (true, true) => "S",
            (false, true) => "J",
            (true, false) when IsExempt(profile, disability) => "R",
            (true, false) when voluntary => "U",
            (true, false) => null,
            (false, false) when voluntary && !IsExempt(profile, disability) => "L",
            _ => "P",
        };
    }

    private static bool IsExempt(EmployeePayProfile profile, string program)
        => (profile?.ExemptPrograms ?? []).Contains(program, StringComparer.OrdinalIgnoreCase);

    private static bool IsIn(PayStatementLine line, string state)
        => line.Jurisdiction is { } jurisdiction && (string.Equals(jurisdiction, state, StringComparison.OrdinalIgnoreCase) || IsUnder(jurisdiction, state));

    private static bool IsUnder(string jurisdiction, string state)
        => jurisdiction.StartsWith(state + "-", StringComparison.OrdinalIgnoreCase);
}
