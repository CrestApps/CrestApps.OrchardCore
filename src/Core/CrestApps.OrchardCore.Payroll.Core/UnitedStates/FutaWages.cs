using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The federal unemployment (FUTA) wages of a year by state and by quarter, and the credit reduction of Schedule A
/// (Form 940): each person's first wages up to the wage base, in the order they were paid, count in the state they were
/// paid in, less what that state's unemployment tax left out.
/// </summary>
public sealed class FutaWages
{
    /// <summary>The start of the names of the form's yearly values that hold a state's rate, such as CreditReduction.CA.</summary>
    public const string RatePrefix = "CreditReduction.";

    private readonly Dictionary<string, decimal> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly decimal[] _quarters = new decimal[4];
    private readonly HashSet<string> _guessed = new(StringComparer.Ordinal);

    private FutaWages()
    {
    }

    /// <summary>Gets the wages of each state, such as US-CA, less what the state's tax left out; under an empty text, those of no known state.</summary>
    public IReadOnlyDictionary<string, decimal> States => _states;

    /// <summary>Gets the people whose state is that of their work site, because their statements have no state unemployment tax, by pay profile.</summary>
    public IReadOnlySet<string> Guessed => _guessed;

    /// <summary>Gets the taxable wages of a quarter.</summary>
    /// <param name="quarter">The quarter, 1 to 4.</param>
    /// <returns>The wages.</returns>
    public decimal Quarter(int quarter)
        => quarter is >= 1 and <= 4 ? _quarters[quarter - 1] : 0;

    /// <summary>
    /// Gets the rates a form has for a year. Only that year's count: a state is a credit reduction state for one year.
    /// </summary>
    /// <param name="form">Form 940.</param>
    /// <param name="year">The year.</param>
    /// <returns>The rate of each state, by its two letters; none when the year has no value at all.</returns>
    public static IReadOnlyDictionary<string, decimal> RatesFor(TaxForm form, int year)
    {
        ArgumentNullException.ThrowIfNull(form);

        var rates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (var value in form.Values.Where(value => value.Year == year && value.Name?.StartsWith(RatePrefix, StringComparison.OrdinalIgnoreCase) == true))
        {
            rates[value.Name[RatePrefix.Length..].Trim()] = value.Amount;
        }

        return rates;
    }

    /// <summary>
    /// Gets the wages of a person that are taxed: the federal rule's wage base, or the form's own.
    /// </summary>
    /// <param name="form">Form 940.</param>
    /// <param name="year">The year.</param>
    /// <param name="rules">The income tax rules that apply on the year's last day.</param>
    /// <returns>The wage base.</returns>
    public static decimal WageBase(TaxForm form, int year, IEnumerable<IncomeTaxRule> rules)
        => rules?.FirstOrDefault(rule => string.Equals(rule.TaxCode, UnitedStatesTaxCodes.Unemployment, StringComparison.OrdinalIgnoreCase))?.WageBase
            ?? TaxFormFormulaContext.ValueFor(form, "WageBase", year)
            ?? 0;

    /// <summary>
    /// Works out the wages of a year.
    /// </summary>
    /// <param name="statements">The year's final statements, reversals included.</param>
    /// <param name="codes">The pay codes, by id.</param>
    /// <param name="workJurisdictions">The jurisdictions of each person's work site, by pay profile.</param>
    /// <param name="wageBase">The wages of a person that are taxed.</param>
    /// <returns>The wages.</returns>
    public static FutaWages Of(IEnumerable<PayStatement> statements, IReadOnlyDictionary<string, PayCode> codes, IReadOnlyDictionary<string, IReadOnlyList<string>> workJurisdictions, decimal wageBase)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(codes);

        var result = new FutaWages();

        foreach (var person in PayrollFilingSums.WithoutVoided(statements).GroupBy(statement => statement.ProfileId ?? statement.StaffMemberId ?? string.Empty, StringComparer.Ordinal))
        {
            var paid = 0m;
            var federal = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var taxedByState = new Dictionary<(string State, string Code), decimal>();

            foreach (var statement in person.OrderBy(statement => statement.PayDate).ThenBy(statement => statement.PeriodEnd))
            {
                var wages = PayrollFilingSums.Wages([statement], codes, IncomeTaxCategories.Unemployment);
                var taxable = Math.Clamp(paid + wages, 0, wageBase) - Math.Clamp(paid, 0, wageBase);

                paid += wages;

                var stateLines = statement.Lines
                    .Where(line => line.Type == PayLineType.Tax && line.TaxCategory == IncomeTaxCategories.Unemployment && IsState(line.Jurisdiction))
                    .ToList();

                foreach (var line in stateLines)
                {
                    taxedByState[(line.Jurisdiction, line.TaxCode)] = taxedByState.GetValueOrDefault((line.Jurisdiction, line.TaxCode)) + (line.SubjectWages ?? line.TaxableWages ?? 0);
                }

                if (taxable == 0)
                {
                    continue;
                }

                result._quarters[(statement.PayDate.Month - 1) / 3] += taxable;

                foreach (var (state, share) in SharesOf(stateLines, person.Key, workJurisdictions, result._guessed))
                {
                    federal[state] = federal.GetValueOrDefault(state) + (taxable * share);
                }
            }

            foreach (var (state, wages) in federal)
            {
                // The wages subject to the state's tax before its base, or for an older statement the taxed ones, whose
                // base is at least the federal one in every state: so state wages below the federal ones are what the
                // state's tax left out. With no state tax on the statements there is nothing to compare with.
                var taxed = taxedByState.Where(pair => string.Equals(pair.Key.State, state, StringComparison.OrdinalIgnoreCase)).Select(pair => (decimal?)pair.Value).Max();

                result._states[state] = result._states.GetValueOrDefault(state) + Math.Max(0, taxed is { } most ? Math.Min(wages, most) : wages);
            }
        }

        return result;
    }

    /// <summary>
    /// Works out the credit reduction of each state with a rate.
    /// </summary>
    /// <param name="rates">The rates, by the state's two letters.</param>
    /// <returns>The states with wages, by their letters.</returns>
    public IReadOnlyList<FutaCreditReduction> Reductions(IReadOnlyDictionary<string, decimal> rates)
    {
        ArgumentNullException.ThrowIfNull(rates);

        return [.. _states
            .Where(pair => pair.Key.Length > 3 && pair.Value > 0)
            .Select(pair => (State: pair.Key[3..].ToUpperInvariant(), Wages: Math.Round(pair.Value, 2, MidpointRounding.AwayFromZero)))
            .Select(pair => new FutaCreditReduction(pair.State, pair.Wages, rates.GetValueOrDefault(pair.State), Math.Round(pair.Wages * rates.GetValueOrDefault(pair.State), 2, MidpointRounding.AwayFromZero)))
            .OrderBy(reduction => reduction.State, StringComparer.Ordinal)];
    }

    // The state the wages of a statement were paid in: by its state unemployment taxes, in proportion when it has more
    // than one state, else the state of the person's work site.
    private static IEnumerable<(string State, decimal Share)> SharesOf(List<PayStatementLine> stateLines, string person, IReadOnlyDictionary<string, IReadOnlyList<string>> workJurisdictions, HashSet<string> guessed)
    {
        var states = stateLines
            .GroupBy(line => line.Jurisdiction, StringComparer.OrdinalIgnoreCase)
            .Select(group => (State: group.Key, Wages: group.Max(line => Math.Abs(line.SubjectWages ?? line.TaxableWages ?? 0))))
            .ToList();

        if (states.Count == 0)
        {
            guessed.Add(person);

            return [(workJurisdictions?.GetValueOrDefault(person)?.FirstOrDefault(IsState) ?? string.Empty, 1)];
        }

        var total = states.Sum(state => state.Wages);

        return total == 0
            ? states.Select(state => (state.State, 1m / states.Count))
            : states.Select(state => (state.State, state.Wages / total));
    }

    private static bool IsState(string jurisdiction)
        => jurisdiction is { Length: 5 } && jurisdiction.StartsWith("US-", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// A row of Schedule A (Form 940).
/// </summary>
/// <param name="State">The state's two letters.</param>
/// <param name="Wages">The FUTA taxable wages.</param>
/// <param name="Rate">The reduction rate, or zero.</param>
/// <param name="Amount">The credit reduction.</param>
public sealed record FutaCreditReduction(string State, decimal Wages, decimal Rate, decimal Amount);
