using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes a state's copies of the year's Forms W-2, with the state's yearly reconciliation when it has one. The Social
/// Security Administration doesn't get them again.
/// </summary>
internal sealed class TaxBanditsStateCopyWriter : TaxBanditsWageWriter
{
    private readonly string _state;
    private readonly JsonObject _reconciliation;
    private readonly TaxBanditsStateData _data;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStateCopyWriter"/> class.
    /// </summary>
    /// <param name="wages">The filing with the year's Forms W-2.</param>
    /// <param name="state">The state's two letters.</param>
    /// <param name="reconciliation">The state's reconciliation, or <see langword="null"/> when the copies go alone.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsStateCopyWriter(PayrollFiling wages, string state, JsonObject reconciliation, Employer employer, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(wages, employer.GetTaxBanditsSettings(), problems, stringLocalizer)
    {
        _state = state;
        _reconciliation = reconciliation;
        _data = new TaxBanditsStateData(wages, employer, problems, stringLocalizer);
    }

    protected override IEnumerable<PayrollFilingPerson> People
        => Filing.People.Where(person => StateAmounts(person).Any());

    protected override IEnumerable<PayrollFilingJurisdictionAmount> StateAmounts(PayrollFilingPerson person)
        => base.StateAmounts(person).Where(amount => string.Equals(amount.Region, $"US-{_state}", StringComparison.OrdinalIgnoreCase));

    protected override void Complete(JsonObject manifest)
    {
        manifest["IsFederalFiling"] = false;
        manifest["IsStateFiling"] = true;
    }

    protected override void Finish(JsonObject content, Employer employer)
    {
        if ((_reconciliation ?? (_state == "MO" ? Missouri(employer) : null)) is { } reconciliation)
        {
            content["StateReconData"] = new JsonObject { [_state] = reconciliation };
        }
    }

    protected override void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        base.Write(record, person, recipient);

        if ((_state == "MD" ? Maryland(recipient) : _data.Write(_state, person)) is { } data)
        {
            record["W2FormData"]["EmployeeStateSpecificData"] = new JsonObject { [_state] = data };
        }
    }

    // The state tells a school district's tax from a city's or a county's by these letters.
    protected override JsonObject Locality(PayrollFilingJurisdictionAmount amount)
    {
        var locality = base.Locality(amount);

        switch (amount.Jurisdiction?.Split('-')[^1].ToUpperInvariant())
        {
            case "SCHOOLDISTRICT":
                locality["TaxTypeCd"] = "E";
                locality["SchoolDistrictNum"] = amount.LocalCode;

                if (string.IsNullOrWhiteSpace(amount.LocalCode))
                {
                    Problems.Add(S["A school district's tax in {0} has no district number: add it to the person's certificate and prepare the filing again.", _state]);
                }

                break;
            case "COUNTY":
                locality["TaxTypeCd"] = "D";
                break;
            case "MUNI":
                locality["TaxTypeCd"] = "C";
                break;
        }

        return locality;
    }

    // Someone who gave no certificate has no exemptions.
    private JsonObject Maryland(TaxBanditsRecipient recipient)
    {
        var certificate = recipient.Profile.ElectionOn("US-MD", new DateOnly(Filing.Year, 12, 31));
        var exemptions = int.TryParse(certificate?.Values.GetValueOrDefault("Exemptions"), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;

        return new JsonObject { ["W4ExemptionCount"] = exemptions };
    }

    // Form MO W-3 only adds the copies up, so it needs no filing of its own.
    private JsonObject Missouri(Employer employer)
    {
        var amounts = People.SelectMany(StateAmounts).Where(amount => !amount.IsLocal).ToList();

        if (string.IsNullOrWhiteSpace(employer.SignatoryName) || string.IsNullOrWhiteSpace(employer.SignatoryTitle))
        {
            Problems.Add(S["The employer needs the name and the title of the person who signs."]);
        }

        return new JsonObject
        {
            ["FormMOW3"] = new JsonObject
            {
                ["MOWithHoldingID"] = amounts.Select(amount => amount.AccountId?.Trim()).FirstOrDefault(account => !string.IsNullOrEmpty(account)),
                ["NumOfW2"] = People.Count(),
                ["TotalMOTaxWHW2"] = Round(amounts.Sum(amount => amount.Tax)),
                ["ContactPersonNm"] = TaxBanditsText.Fit(employer.SignatoryName, 35),
                ["Title"] = TaxBanditsText.Fit(employer.SignatoryTitle, 35),
            },
        };
    }
}
