using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes a set of statements, one for each person of a filing, as the TaxBandits API 1.7.3 takes them. The full tax ids
/// are left out: the channel adds them on the way, so they are never kept with the submission.
/// </summary>
internal abstract class TaxBanditsStatementWriter
{
    /// <summary>
    /// The most forms one call takes.
    /// </summary>
    public const int MaximumForms = 250;

    private const int PersonNameLength = 20;

    internal readonly IStringLocalizer S;

    protected TaxBanditsStatementWriter(PayrollFiling filing, IList<string> problems, IStringLocalizer stringLocalizer)
    {
        Filing = filing;
        Problems = problems;
        S = stringLocalizer;
    }

    protected PayrollFiling Filing { get; }

    protected IList<string> Problems { get; }

    /// <summary>
    /// Writes the forms.
    /// </summary>
    /// <param name="employer">The employer that paid.</param>
    /// <param name="recipients">The people paid, by pay profile.</param>
    /// <returns>The body of the call that saves them.</returns>
    public JsonObject Write(Employer employer, IReadOnlyDictionary<string, TaxBanditsRecipient> recipients)
    {
        var people = People.ToList();

        if (people.Count == 0)
        {
            Problems.Add(S["The filing has no one to report."]);
        }
        else if (people.Count > MaximumForms)
        {
            Problems.Add(S["TaxBandits takes at most {0} forms at a time, and the filing has {1}: file it on the agency's own site.", MaximumForms, people.Count]);
        }

        var manifest = new JsonObject
        {
            ["TaxYear"] = Filing.Year.ToString(CultureInfo.InvariantCulture),
            ["IsFederalFiling"] = true,
            ["IsStateFiling"] = false,
            ["IsPostal"] = false,
            ["IsOnlineAccess"] = false,
            ["IsScheduleFiling"] = false,
        };

        Complete(manifest);

        var content = new JsonObject
        {
            ["SubmissionManifest"] = manifest,
            ["ReturnHeader"] = new JsonObject { ["Business"] = Business(new TaxBanditsBusinessWriter(Problems, S), employer) },
            ["ReturnData"] = new JsonArray([.. people.Select(person => (JsonNode)Form(person, recipients.GetValueOrDefault(person.ProfileId ?? string.Empty)))]),
        };

        Finish(content, employer);

        return content;
    }

    /// <summary>
    /// Gets the people to report.
    /// </summary>
    protected virtual IEnumerable<PayrollFilingPerson> People
        => Filing.People;

    protected virtual void Complete(JsonObject manifest)
    {
    }

    protected virtual void Finish(JsonObject content, Employer employer)
    {
    }

    protected virtual JsonObject Business(TaxBanditsBusinessWriter writer, Employer employer)
        => writer.Write(employer);

    protected abstract void Write(JsonObject record, PayrollFilingPerson person, TaxBanditsRecipient recipient);

    protected void WriteAddress(JsonObject form, PayrollFilingPerson person, EmployeePayProfile profile)
    {
        if (!TaxBanditsText.IsComplete(profile.HomeAddress))
        {
            Problems.Add(S["{0} needs a complete address in the United States on the pay profile, with a two-letter state and a ZIP code.", person.Name]);
        }

        form["IsForeign"] = false;
        form["USAddress"] = TaxBanditsText.Address(profile.HomeAddress);
    }

    protected void WriteName(JsonObject form, PayrollFilingPerson person)
    {
        var (first, middle, last, suffix) = PersonNames.Split(person.Name);

        if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(last) || new[] { first, middle, last }.Any(part => part?.Length > PersonNameLength))
        {
            Problems.Add(S["{0} needs a first and a last name of at most {1} characters each.", person.Name, PersonNameLength]);
        }

        form["FirstNm"] = first;
        form["MiddleNm"] = string.IsNullOrEmpty(middle) ? null : middle;
        form["LastNm"] = last;
        form["Suffix"] = suffix;
    }

    protected static decimal Box(PayrollFilingPerson person, string number)
        => Round(person.Boxes.GetValueOrDefault(number));

    protected static decimal Round(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Writes the codes of a person's tipped occupations.
    /// </summary>
    /// <param name="amounts">The form's amounts.</param>
    /// <param name="person">The person.</param>
    /// <param name="box">The box with the codes.</param>
    /// <param name="name">What TaxBandits calls the first and the second, without their number.</param>
    protected static void WriteOccupations(JsonObject amounts, PayrollFilingPerson person, string box, string name)
    {
        var codes = (person.Codes?.GetValueOrDefault(box) ?? string.Empty).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);

        for (var index = 0; index < codes.Length && index < 2; index++)
        {
            amounts[$"{name}{index + 1}"] = codes[index];
        }
    }

    private JsonObject Form(PayrollFilingPerson person, TaxBanditsRecipient recipient)
    {
        var record = new JsonObject
        {
            ["SequenceId"] = person.ProfileId,
            ["IsPostal"] = false,
            ["IsOnlineAccess"] = false,
            ["IsForced"] = false,
        };

        if (recipient?.Profile is null)
        {
            Problems.Add(S["{0} no longer has a pay profile, which has the address and the tax id of the form.", person.Name]);

            return record;
        }

        if (recipient.IsUnreadable)
        {
            Problems.Add(S["The tax id of {0} can't be read on this site: enter it again on the pay profile.", person.Name]);
        }

        Write(record, person, recipient);

        return record;
    }
}
