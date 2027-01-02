using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the Forms 1099-NEC of a payroll filing for the Internal Revenue Service, or a state's copies of them.
/// </summary>
internal class TaxBanditsContractorWriter : TaxBanditsStatementWriter
{
    private readonly IEnumerable<PayrollFilingPerson> _people;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsContractorWriter"/> class.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="people">The contractors to report.</param>
    /// <param name="state">The state that gets its copies, or <see langword="null"/> for the Internal Revenue Service.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsContractorWriter(PayrollFiling filing, IEnumerable<PayrollFilingPerson> people, string state, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, problems, stringLocalizer)
    {
        _people = state is null ? people : people.Where(person => person.JurisdictionAmounts.Any(amount => string.Equals(amount.Region, $"US-{state}", StringComparison.OrdinalIgnoreCase)));
        State = state;
    }

    protected string State { get; }

    protected override IEnumerable<PayrollFilingPerson> People
        => _people;

    protected override void Complete(JsonObject manifest)
    {
        manifest["IRSFilingType"] = "IRIS";
        manifest["IsFederalFiling"] = State is null;
        manifest["IsStateFiling"] = State is not null;
    }

    protected override void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        record["Recipient"] = Recipient(person, person, recipient);
        record["NECFormData"] = Amounts(person);
    }

    /// <summary>
    /// Writes who was paid.
    /// </summary>
    /// <param name="subject">The person the messages name.</param>
    /// <param name="named">The statement with the name to write.</param>
    /// <param name="recipient">The pay profile and the tax id.</param>
    /// <returns>The recipient, without the tax id.</returns>
    protected JsonObject Recipient(PayrollFilingPerson subject, PayrollFilingPerson named, TaxBanditsRecipient recipient)
    {
        var kind = TaxBanditsTaxIds.KindOf(recipient.TaxId);

        if (kind is null)
        {
            Problems.Add(S["Type the tax id of {0} on the pay profile with its dashes, 12-3456789 for a business or 123-45-6789 for a person: the form asks which it is.", subject.Name]);
        }

        var form = new JsonObject
        {
            ["TINType"] = kind,
            ["TIN"] = null,
        };

        if (TaxBanditsTaxIds.IsPerson(kind))
        {
            WriteName(form, named);
        }
        else
        {
            form["FirstPayeeNm"] = TaxBanditsText.Fit(named.Name, 75);
        }

        WriteAddress(form, subject, recipient.Profile);

        return form;
    }

    /// <summary>
    /// Writes the boxes of a form, with the state's own for its copy.
    /// </summary>
    /// <param name="person">The contractor.</param>
    /// <returns>The boxes.</returns>
    protected JsonObject Amounts(PayrollFilingPerson person)
    {
        var amounts = new JsonObject
        {
            ["B1NEC"] = Box(person, "1"),
            ["B2IsDirectSales"] = false,
            ["B4FedTaxWH"] = Box(person, "4"),
            ["Is2ndTINnot"] = false,
        };

        // An amount that isn't there is left out: TaxBandits refuses an empty one.
        if (Box(person, "1b") > 0)
        {
            amounts["B1bCashTips"] = Box(person, "1b");
            WriteOccupations(amounts, person, "1c", "B1cTTOC");
        }

        if (Box(person, "1d") > 0)
        {
            amounts["B1dOvertimeComp"] = Box(person, "1d");
        }

        if (State is not null)
        {
            var paid = TaxBanditsStateCopies.AmountsOf(person, State).ToList();

            amounts["States"] = new JsonArray(new JsonObject
            {
                ["StateCd"] = State,
                ["StateWH"] = Round(paid.Sum(amount => amount.Tax)),
                ["StateIdNum"] = paid.Select(amount => amount.AccountId?.Trim()).FirstOrDefault(account => !string.IsNullOrEmpty(account)),
                ["StateIncome"] = Round(paid.Sum(amount => amount.Wages)),
            });
        }

        return amounts;
    }
}
