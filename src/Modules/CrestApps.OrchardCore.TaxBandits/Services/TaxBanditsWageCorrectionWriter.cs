using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes Forms W-2c, the corrections of filed Forms W-2, for the Social Security Administration or for one state. Only
/// the people with a change are sent.
/// </summary>
internal sealed class TaxBanditsWageCorrectionWriter : TaxBanditsWageWriter
{
    // TaxBandits has no list of more codes on this form.
    private const int MaximumCodes = 4;

    private readonly TaxForm _form;
    private readonly string _state;
    private readonly Dictionary<string, FormW2cPerson> _people;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsWageCorrectionWriter"/> class.
    /// </summary>
    /// <param name="filing">The amended filing.</param>
    /// <param name="corrections">What it corrects.</param>
    /// <param name="state">The state to correct, or <see langword="null"/> for the Social Security Administration.</param>
    /// <param name="settings">What TaxBandits needs to know of the employer.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsWageCorrectionWriter(PayrollFiling filing, TaxBanditsWageCorrections corrections, string state, TaxBanditsEmployerSettings settings, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, settings, problems, stringLocalizer)
    {
        _form = corrections.Form;
        _state = state;
        _people = corrections.For(state).ToDictionary(person => person.Subject.ProfileId ?? string.Empty, StringComparer.Ordinal);

        if (state is null)
        {
            foreach (var person in corrections.People.Where(person => person.Before is null))
            {
                problems.Add(S["{0} was not on the filed form and needs an original Form W-2, which can't go with corrections: file these forms on the agency's own site.", person.Subject.Name]);
            }
        }
    }

    /// <inheritdoc />
    protected override IEnumerable<PayrollFilingPerson> People
        => _people.Values.Select(person => person.Subject);

    /// <inheritdoc />
    protected override void Complete(JsonObject manifest)
    {
        manifest["IsFederalFiling"] = _state is null;
        manifest["IsStateFiling"] = _state is not null;
    }

    /// <inheritdoc />
    protected override void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        var correction = _people[person.ProfileId];

        RequireSocialSecurityNumber(person, recipient);

        // A filing keeps only the last digits of a number, and the form asks for the whole one that was filed.
        if (correction.IsTaxIdChanged)
        {
            Problems.Add(S["The social security number of {0} changed, and the site doesn't keep the one that was filed: file this Form W-2c on the agency's own site.", person.Name]);
        }

        var employee = new JsonObject { ["SSN"] = null };

        WriteName(employee, correction.Before);
        WriteAddress(employee, person, recipient.Profile);

        JsonObject corrected = null;

        if (correction.IsNameChanged)
        {
            corrected = new JsonObject { ["SSN"] = null };
            WriteName(corrected, correction.Now);
        }

        var (before, now) = _state is null ? Boxes(correction) : State(correction);

        record["Manifest"] = new JsonObject
        {
            ["SequenceId"] = person.ProfileId,
            ["IsEmployeeSSNNameCorrection"] = corrected is not null,
        };
        record["PrevReportedEmployeeData"] = employee;
        record["CorrectedEmployeeData"] = corrected;
        record["PrevReportedW2FormData"] = before;
        record["CorrectedW2FormData"] = now;
    }

    private (JsonObject Before, JsonObject Now) Boxes(FormW2cPerson person)
    {
        var (before, now) = (new JsonObject(), new JsonObject());
        var codes = new List<string>();
        var changed = person.ListBoxes(_form);

        // TaxBandits compares a tax with its wages, so these boxes go together, and it marks the ones that differ.
        foreach (var (box, name) in changed.Count > 0 ? BoxNames : new Dictionary<string, string>())
        {
            before[name] = Box(person.Before, box);
            now[name] = Box(person.Now, box);
        }

        foreach (var field in changed)
        {
            if (field.Number.Length > 2 && field.Number.StartsWith("12", StringComparison.Ordinal))
            {
                codes.Add(field.Number);
            }
            else if (!BoxNames.ContainsKey(field.Number))
            {
                Problems.Add(S["'{0}' of {1} changed, which can't be corrected through TaxBandits: file this Form W-2c on the agency's own site.", field.Label ?? field.Number, person.Subject.Name]);
            }

            if (!field.IsText && person.Now.Boxes.GetValueOrDefault(field.Number) < 0)
            {
                Problems.Add(S["{0} has an amount below zero, which Form W-2 can't report.", person.Subject.Name]);
            }
        }

        if (codes.Count > MaximumCodes)
        {
            Problems.Add(S["{0} has {1} codes to correct in box 12, and TaxBandits takes at most {2}.", person.Subject.Name, codes.Count, MaximumCodes]);
        }

        foreach (var (letter, code) in Letters.Zip(codes))
        {
            WriteCode(before, letter, code, Box(person.Before, code));
            WriteCode(now, letter, code, Box(person.Now, code));
        }

        if (HasRetirementPlan(person.Before) != HasRetirementPlan(person.Now))
        {
            before[RetirementPlan] = HasRetirementPlan(person.Before);
            now[RetirementPlan] = HasRetirementPlan(person.Now);
        }

        return (before, now);
    }

    // A code that is on one of the two forms only has an amount of zero, and no code, on the other: TaxBandits sees no
    // difference without the amount, and refuses a code of zero.
    private static void WriteCode(JsonObject form, char letter, string code, decimal amount)
    {
        form[$"B12{letter}Cd"] = amount == 0 ? null : code[2..];
        form[$"B12{letter}Amt"] = amount;
    }

    private (JsonObject Before, JsonObject Now) State(FormW2cPerson person)
    {
        var places = TaxBanditsWageCorrections.PlacesOf(person, _state);
        var before = places.Select(place => place.Before).Where(HasAmount).ToList();
        var now = places.Select(place => place.Now).Where(HasAmount).ToList();
        var account = now.Concat(before).Select(amount => amount.AccountId).FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));

        if (account is null)
        {
            RequireAccount($"US-{_state}", person.Subject);
        }

        var corrected = Amounts(now);

        corrected["StateCorrectionType"] = before.Count == 0 ? "NEW" : now.Count == 0 ? "VOID" : "CORRECTION";

        return (
            new JsonObject { ["States"] = before.Count == 0 ? new JsonArray() : new JsonArray(Amounts(before)) },
            new JsonObject { ["States"] = new JsonArray(corrected) });

        JsonObject Amounts(List<PayrollFilingJurisdictionAmount> amounts)
            => new()
            {
                ["B15StateCd"] = _state,
                ["B15StateIdNum"] = account?.Trim(),
                ["B16StateWages"] = Round(amounts.Where(amount => !amount.IsLocal).Sum(amount => amount.Wages)),
                ["B17StateTax"] = Round(amounts.Where(amount => !amount.IsLocal).Sum(amount => amount.Tax)),
                ["LocalityData"] = new JsonArray([.. amounts.Where(amount => amount.IsLocal).Select(amount => (JsonNode)Locality(amount))]),
            };
    }

    private static bool HasAmount(PayrollFilingJurisdictionAmount amount)
        => amount is not null && (amount.Wages != 0 || amount.Tax != 0);
}
