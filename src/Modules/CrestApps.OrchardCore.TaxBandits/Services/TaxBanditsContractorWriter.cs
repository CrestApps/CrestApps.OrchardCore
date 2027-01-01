using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the Forms 1099-NEC of a payroll filing as the TaxBandits API 1.7.3 takes them. The full tax ids are left out:
/// the channel adds them on the way, so they are never kept with the submission.
/// </summary>
internal sealed class TaxBanditsContractorWriter
{
    /// <summary>
    /// The most forms one call takes.
    /// </summary>
    public const int MaximumForms = 250;

    private const int PersonNameLength = 20;

    private readonly PayrollFiling _filing;
    private readonly IList<string> _problems;

    internal readonly IStringLocalizer S;

    public TaxBanditsContractorWriter(PayrollFiling filing, IList<string> problems, IStringLocalizer stringLocalizer)
    {
        _filing = filing;
        _problems = problems;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes the forms.
    /// </summary>
    /// <param name="employer">The employer that paid.</param>
    /// <param name="recipients">The people paid, by pay profile.</param>
    /// <returns>The body of the call that saves them.</returns>
    public JsonObject Write(Employer employer, IReadOnlyDictionary<string, TaxBanditsRecipient> recipients)
    {
        if (_filing.People.Count == 0)
        {
            _problems.Add(S["The filing has no one to report."]);
        }
        else if (_filing.People.Count > MaximumForms)
        {
            _problems.Add(S["TaxBandits takes at most {0} forms at a time, and the filing has {1}: file it on the agency's own site.", MaximumForms, _filing.People.Count]);
        }

        return new JsonObject
        {
            ["SubmissionManifest"] = new JsonObject
            {
                ["TaxYear"] = _filing.Year.ToString(CultureInfo.InvariantCulture),
                ["IRSFilingType"] = "IRIS",
                ["IsFederalFiling"] = true,
                ["IsStateFiling"] = false,
                ["IsPostal"] = false,
                ["IsOnlineAccess"] = false,
                ["IsScheduleFiling"] = false,
            },
            ["ReturnHeader"] = new JsonObject { ["Business"] = new TaxBanditsBusinessWriter(_problems, S).Write(employer) },
            ["ReturnData"] = new JsonArray([.. _filing.People.Select(person => (JsonNode)Form(person, recipients.GetValueOrDefault(person.ProfileId)))]),
        };
    }

    private JsonObject Form(PayrollFilingPerson person, TaxBanditsRecipient recipient)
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
            var codes = (person.Codes?.GetValueOrDefault("1c") ?? string.Empty).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);

            amounts["B1bCashTips"] = Box(person, "1b");

            for (var index = 0; index < codes.Length && index < 2; index++)
            {
                amounts[$"B1cTTOC{index + 1}"] = codes[index];
            }
        }

        if (Box(person, "1d") > 0)
        {
            amounts["B1dOvertimeComp"] = Box(person, "1d");
        }

        return new JsonObject
        {
            ["SequenceId"] = person.ProfileId,
            ["IsPostal"] = false,
            ["IsOnlineAccess"] = false,
            ["IsForced"] = false,
            ["Recipient"] = Recipient(person, recipient),
            ["NECFormData"] = amounts,
        };
    }

    private JsonObject Recipient(PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        if (recipient?.Profile is not { } profile)
        {
            _problems.Add(S["{0} no longer has a pay profile, which has the address and the tax id of the form.", person.Name]);

            return [];
        }

        if (recipient.IsUnreadable)
        {
            _problems.Add(S["The tax id of {0} can't be read on this site: enter it again on the pay profile.", person.Name]);
        }

        var kind = TaxBanditsTaxIds.KindOf(recipient.TaxId);

        if (kind is null)
        {
            _problems.Add(S["Type the tax id of {0} on the pay profile with its dashes, 12-3456789 for a business or 123-45-6789 for a person: the form asks which it is.", person.Name]);
        }

        if (!TaxBanditsText.IsComplete(profile.HomeAddress))
        {
            _problems.Add(S["{0} needs a complete address in the United States on the pay profile, with a two-letter state and a ZIP code.", person.Name]);
        }

        var form = new JsonObject
        {
            ["TINType"] = kind,
            ["TIN"] = null,
            ["IsForeign"] = false,
            ["USAddress"] = TaxBanditsText.Address(profile.HomeAddress),
        };

        if (!TaxBanditsTaxIds.IsPerson(kind))
        {
            form["FirstPayeeNm"] = TaxBanditsText.Fit(person.Name, 75);

            return form;
        }

        var (first, middle, last, suffix) = PersonNames.Split(person.Name);

        if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(last) || new[] { first, middle, last }.Any(part => part?.Length > PersonNameLength))
        {
            _problems.Add(S["{0} needs a first and a last name of at most {1} characters each.", person.Name, PersonNameLength]);
        }

        form["FirstNm"] = first;
        form["MiddleNm"] = string.IsNullOrEmpty(middle) ? null : middle;
        form["LastNm"] = last;
        form["Suffix"] = suffix;

        return form;
    }

    private static decimal Box(PayrollFilingPerson person, string number)
        => Math.Round(person.Boxes.GetValueOrDefault(number), 2, MidpointRounding.AwayFromZero);
}
