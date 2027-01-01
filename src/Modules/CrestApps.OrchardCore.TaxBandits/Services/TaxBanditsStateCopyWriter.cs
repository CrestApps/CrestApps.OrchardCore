using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes a state's copies of the year's Forms W-2 with the state's yearly reconciliation. The Social Security
/// Administration doesn't get them again.
/// </summary>
internal sealed class TaxBanditsStateCopyWriter : TaxBanditsWageWriter
{
    private readonly string _state;
    private readonly JsonObject _reconciliation;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStateCopyWriter"/> class.
    /// </summary>
    /// <param name="wages">The filing with the year's Forms W-2.</param>
    /// <param name="state">The state's two letters.</param>
    /// <param name="reconciliation">The state's reconciliation.</param>
    /// <param name="settings">What TaxBandits needs to know of the employer.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsStateCopyWriter(PayrollFiling wages, string state, JsonObject reconciliation, TaxBanditsEmployerSettings settings, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(wages, settings, problems, stringLocalizer)
    {
        _state = state;
        _reconciliation = reconciliation;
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
        => content["StateReconData"] = new JsonObject { [_state] = _reconciliation };

    protected override void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        base.Write(record, person, recipient);

        if (_state == "MD")
        {
            // Someone who gave no certificate has no exemptions.
            var certificate = recipient.Profile.ElectionOn("US-MD", new DateOnly(Filing.Year, 12, 31));
            var exemptions = int.TryParse(certificate?.Values.GetValueOrDefault("Exemptions"), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;

            record["W2FormData"]["EmployeeStateSpecificData"] = new JsonObject { ["MD"] = new JsonObject { ["W4ExemptionCount"] = exemptions } };
        }
    }
}
