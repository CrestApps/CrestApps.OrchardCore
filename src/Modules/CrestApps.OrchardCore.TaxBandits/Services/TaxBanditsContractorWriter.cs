using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the Forms 1099-NEC of a payroll filing.
/// </summary>
internal sealed class TaxBanditsContractorWriter : TaxBanditsStatementWriter
{
    public TaxBanditsContractorWriter(PayrollFiling filing, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, problems, stringLocalizer)
    {
    }

    protected override void Complete(JsonObject manifest)
        => manifest["IRSFilingType"] = "IRIS";

    protected override void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        var kind = TaxBanditsTaxIds.KindOf(recipient.TaxId);

        if (kind is null)
        {
            Problems.Add(S["Type the tax id of {0} on the pay profile with its dashes, 12-3456789 for a business or 123-45-6789 for a person: the form asks which it is.", person.Name]);
        }

        var form = new JsonObject
        {
            ["TINType"] = kind,
            ["TIN"] = null,
        };

        if (TaxBanditsTaxIds.IsPerson(kind))
        {
            WriteName(form, person);
        }
        else
        {
            form["FirstPayeeNm"] = TaxBanditsText.Fit(person.Name, 75);
        }

        WriteAddress(form, person, recipient.Profile);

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

        record["Recipient"] = form;
        record["NECFormData"] = amounts;
    }
}
