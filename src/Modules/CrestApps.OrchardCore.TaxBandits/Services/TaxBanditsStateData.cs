using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes what a few states ask for on their copies of Forms W-2 besides the wages and the income tax, under the names
/// TaxBandits gives it.
/// </summary>
internal sealed class TaxBanditsStateData
{
    // TaxBandits takes at most this long a plan number.
    private const int PlanNumberLength = 14;

    private readonly PayrollFiling _filing;
    private readonly Employer _employer;
    private readonly IList<string> _problems;

    internal readonly IStringLocalizer S;

    public TaxBanditsStateData(PayrollFiling filing, Employer employer, IList<string> problems, IStringLocalizer stringLocalizer)
    {
        _filing = filing;
        _employer = employer;
        _problems = problems;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes a person's amounts.
    /// </summary>
    /// <param name="state">The state's two letters.</param>
    /// <param name="person">The person.</param>
    /// <returns>The amounts, or <see langword="null"/> when the state asks for none.</returns>
    public JsonObject Write(string state, PayrollFilingPerson person)
    {
        if (state is not ("MA" or "NJ" or "OR"))
        {
            return null;
        }

        var taxes = person.JurisdictionAmounts.FirstOrDefault(amount => !amount.IsLocal && string.Equals(amount.Region, $"US-{state}", StringComparison.OrdinalIgnoreCase))?.Taxes;

        if (taxes is null)
        {
            _problems.Add(S["The filing doesn't have every tax {0} paid to {1}, which the state asks for: prepare the filing again.", person.Name, state]);

            return null;
        }

        return state switch
        {
            "MA" => new JsonObject { ["EeContributionMAPFML"] = Tax(taxes, "US-MA-PFML-EE") },
            "OR" => new JsonObject
            {
                ["TaxableWagesForStateTransitTax"] = Wages(taxes, "US-OR-STT"),
                ["StateTransitTaxWH"] = Tax(taxes, "US-OR-STT"),
            },
            _ => NewJersey(person, taxes),
        };
    }

    private JsonObject NewJersey(PayrollFilingPerson person, IList<PayrollFilingTaxAmount> taxes)
    {
        var data = new JsonObject
        {
            ["CombNJUnempInsWrkFrceDevProgHCSubWH"] = Tax(taxes, "US-NJ-SUI-EE", "US-NJ-WF-EE"),
            ["DeffCompAmt"] = Round(person.Boxes.GetValueOrDefault("12D")),
            ["IsRetirementPlan"] = UnitedStatesEfw2.RetirementPlanCodes.Any(box => person.Boxes.GetValueOrDefault(box) > 0),
        };

        // TaxBandits takes these two only with the number of a private plan.
        WritePlan(data, "US-NJ-FLI", "PvtFmlLeaveInsuranceNum", "FmlLeaveInsuranceWH", Tax(taxes, "US-NJ-FLI"));
        WritePlan(data, "US-NJ-TDI", "PvtDisabilityPlanNum", "DisabilityInsuranceWH", Tax(taxes, "US-NJ-TDI-EE"));

        return data;
    }

    private void WritePlan(JsonObject data, string program, string number, string amount, decimal tax)
    {
        var plan = _employer.PrivatePlans?
            .Where(plan => string.Equals(plan.Program, program, StringComparison.OrdinalIgnoreCase) && plan.EffectiveFrom.Year <= _filing.Year && (plan.EffectiveTo is not { } to || to.Year >= _filing.Year))
            .MaxBy(plan => plan.EffectiveFrom);

        if (plan is null)
        {
            return;
        }

        var approval = plan.Approval?.Trim();

        if (string.IsNullOrEmpty(approval) || approval.Length > PlanNumberLength)
        {
            var problem = S["The private plan {0} needs its number on the employer, at most {1} characters.", program, PlanNumberLength].Value;

            // It is the employer's, so it is said once and not for each person.
            if (!_problems.Contains(problem))
            {
                _problems.Add(problem);
            }
        }

        data[number] = approval;
        data[amount] = tax;
    }

    private static decimal Tax(IList<PayrollFilingTaxAmount> taxes, params string[] codes)
        => Round(taxes.Where(tax => codes.Contains(tax.TaxCode, StringComparer.OrdinalIgnoreCase)).Sum(tax => tax.Tax));

    private static decimal Wages(IList<PayrollFilingTaxAmount> taxes, string code)
        => Round(taxes.Where(tax => string.Equals(tax.TaxCode, code, StringComparison.OrdinalIgnoreCase)).Sum(tax => tax.Wages));

    private static decimal Round(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
