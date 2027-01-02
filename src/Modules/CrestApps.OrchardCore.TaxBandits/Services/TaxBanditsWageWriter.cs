using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the Forms W-2 of a payroll filing. TaxBandits makes Form W-3, the totals, itself.
/// </summary>
internal class TaxBanditsWageWriter : TaxBanditsStatementWriter
{
    private const int MaximumCodes = 12;

    /// <summary>
    /// The field that says whether the person is in a retirement plan.
    /// </summary>
    protected const string RetirementPlan = "B13IsRetPlan";

    /// <summary>
    /// The letters of box 12. The first four codes have fields of their own; the next ones go in a list, one in each entry.
    /// </summary>
    protected const string Letters = "abcdefghijkl";

    /// <summary>
    /// The fields of the boxes with one amount.
    /// </summary>
    protected static readonly IReadOnlyDictionary<string, string> BoxNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["1"] = "B1Wages",
        ["2"] = "B2FedTaxWH",
        ["3"] = "B3SocSecWages",
        ["4"] = "B4SocSecTaxWH",
        ["5"] = "B5MediWages",
        ["6"] = "B6MediTaxWH",
        ["7"] = "B7SocSecTips",
        ["8"] = "B8AllocatedTips",
        ["10"] = "B10DependtCareBenefits",
    };

    private readonly TaxBanditsEmployerSettings _settings;

    public TaxBanditsWageWriter(PayrollFiling filing, TaxBanditsEmployerSettings settings, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, problems, stringLocalizer)
    {
        _settings = settings;
    }

    protected override JsonObject Business(TaxBanditsBusinessWriter writer, Employer employer)
    {
        var business = writer.WriteContact(employer);

        business["KindOfEmployer"] = _settings.KindOfEmployer ?? TaxBanditsEmployerKinds.DefaultEmployer;
        business["KindOfPayer"] = _settings.KindOfPayer ?? TaxBanditsEmployerKinds.DefaultPayer;

        return business;
    }

    protected override void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        RequireSocialSecurityNumber(person, recipient);

        var form = new JsonObject { ["SSN"] = null };

        WriteName(form, person);
        WriteAddress(form, person, recipient.Profile);

        record["Employee"] = form;
        record["W2FormData"] = Amounts(person);
    }

    /// <summary>
    /// Asks for a social security number when there is none.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="recipient">The person's tax id.</param>
    protected void RequireSocialSecurityNumber(PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        if (TaxBanditsTaxIds.KindOf(recipient.TaxId) != TaxBanditsTaxIds.SocialSecurity)
        {
            Problems.Add(S["{0} needs a social security number on the pay profile, typed with its dashes as in 123-45-6789.", person.Name]);
        }
    }

    /// <summary>
    /// Asks for the employer's account in a state.
    /// </summary>
    /// <param name="region">The state.</param>
    /// <param name="person">The person whose form needs it.</param>
    protected void RequireAccount(string region, PayrollFilingPerson person)
        => Problems.Add(S["The employer has no account ID for {0}, which the Form W-2 of {1} needs: add the one the agency gave to its tax registrations.", region, person.Name]);

    /// <summary>
    /// Gets whether a person is in a retirement plan.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns><see langword="true"/> when one of its codes is on the form.</returns>
    protected static bool HasRetirementPlan(PayrollFilingPerson person)
        => UnitedStatesEfw2.RetirementPlanCodes.Any(box => Box(person, box) > 0);

    /// <summary>
    /// Gets the state and local amounts to report of a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns>The amounts.</returns>
    protected virtual IEnumerable<PayrollFilingJurisdictionAmount> StateAmounts(PayrollFilingPerson person)
        => person.JurisdictionAmounts.Where(amount => amount.Wages != 0 || amount.Tax != 0);

    /// <summary>
    /// Writes a local tax.
    /// </summary>
    /// <param name="amount">The amounts of the place.</param>
    /// <returns>The entry.</returns>
    protected virtual JsonObject Locality(PayrollFilingJurisdictionAmount amount)
        => new()
        {
            ["LocalWages"] = Round(amount.Wages),
            ["LocalTax"] = Round(amount.Tax),
            ["LocalityNm"] = TaxBanditsText.Fit(amount.Name ?? amount.LocalCode ?? amount.Jurisdiction, 20),
        };

    private JsonObject Amounts(PayrollFilingPerson person)
    {
        if (person.Boxes.Any(box => box.Value < 0))
        {
            Problems.Add(S["{0} has an amount below zero, which Form W-2 can't report.", person.Name]);
        }

        if (Box(person, "11") != 0)
        {
            Problems.Add(S["{0} has an amount in box 11, and TaxBandits doesn't say clearly which of its two fields is for which kind of plan: file this year's Forms W-2 with the Social Security Administration's own file.", person.Name]);
        }

        var amounts = new JsonObject();

        foreach (var (box, name) in BoxNames)
        {
            amounts[name] = Box(person, box);
        }

        amounts["B13IsStatEmp"] = false;
        amounts[RetirementPlan] = HasRetirementPlan(person);
        amounts["B13Is3rdPartySickPay"] = false;

        WriteCodes(amounts, person);

        if (Box(person, "12TP") > 0)
        {
            WriteOccupations(amounts, person, "14b", "B14bTTOC");
        }

        amounts["States"] = new JsonArray([.. StateAmounts(person)
            .GroupBy(amount => amount.Region, StringComparer.OrdinalIgnoreCase)
            .Select(state => (JsonNode)State(person, state.Key, [.. state]))]);

        return amounts;
    }

    private void WriteCodes(JsonObject amounts, PayrollFilingPerson person)
    {
        var codes = person.Boxes
            .Where(box => box.Key.Length > 2 && box.Key.StartsWith("12", StringComparison.Ordinal) && Round(box.Value) != 0)
            .OrderBy(box => box.Key.Length)
            .ThenBy(box => box.Key, StringComparer.Ordinal)
            .ToList();

        if (codes.Count > MaximumCodes)
        {
            Problems.Add(S["{0} has {1} codes in box 12, and TaxBandits takes at most {2}.", person.Name, codes.Count, MaximumCodes]);
        }

        var more = new JsonArray();

        foreach (var (letter, box) in Letters.Zip(codes))
        {
            var entry = letter <= 'd' ? amounts : [];

            entry[$"B12{letter}Cd"] = box.Key[2..];
            entry[$"B12{letter}Amt"] = Round(box.Value);

            if (letter > 'd')
            {
                more.Add((JsonNode)entry);
            }
        }

        if (more.Count > 0)
        {
            amounts["AddnlCdDetails"] = more;
        }
    }

    private JsonObject State(PayrollFilingPerson person, string region, List<PayrollFilingJurisdictionAmount> amounts)
    {
        var state = amounts.Where(amount => !amount.IsLocal).ToList();
        var code = region?.Split('-')[^1].ToUpperInvariant();
        var account = state.Select(amount => amount.AccountId).FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));

        // TaxBandits refuses a state without one, also when only a local tax is reported.
        if (account is null)
        {
            RequireAccount(region, person);
        }

        return new JsonObject
        {
            ["B15StateCd"] = code,
            ["B15StateIdNum"] = account?.Trim(),
            ["B16StateWages"] = Round(state.Sum(amount => amount.Wages)),
            ["B17StateTax"] = Round(state.Sum(amount => amount.Tax)),
            ["LocalityData"] = new JsonArray([.. amounts.Where(amount => amount.IsLocal).Select(amount => (JsonNode)Locality(amount))]),
        };
    }
}
