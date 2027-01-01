using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the employer as TaxBandits takes it on every form, and lists what it still lacks.
/// </summary>
internal sealed class TaxBanditsBusinessWriter
{
    private readonly IList<string> _problems;

    internal readonly IStringLocalizer S;

    public TaxBanditsBusinessWriter(IList<string> problems, IStringLocalizer stringLocalizer)
    {
        _problems = problems;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes the employer of a return it signs: who to ask, who signs and with which title.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="settings">What TaxBandits needs to know of it.</param>
    /// <returns>The employer.</returns>
    public JsonObject WriteSigner(Employer employer, TaxBanditsEmployerSettings settings, bool needsPin = true)
    {
        var business = WriteContact(employer);

        Require(!string.IsNullOrWhiteSpace(employer.SignatoryName), S["The employer has no name of the person who signs."]);
        Require(TaxBanditsBusinessTypes.Allows(settings.BusinessType, settings.SignerTitle), S["Choose the kind of business and the title of the person who signs on the employer's 'TaxBandits' card."]);
        Require(!needsPin || settings.StoredPin.IsSet, S["The employer has no signature PIN on its 'TaxBandits' card."]);

        business["BusinessType"] = settings.BusinessType;
        business["SigningAuthority"] = new JsonObject
        {
            ["Name"] = TaxBanditsText.Fit(employer.SignatoryName, 35),
            ["Phone"] = (string)business["Phone"],
            ["BusinessMemberType"] = settings.SignerTitle,
        };

        return business;
    }

    /// <summary>
    /// Writes the employer the way the newer version of the API takes it, for the states' returns.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="settings">The employer's settings for TaxBandits.</param>
    /// <returns>The business.</returns>
    public JsonObject WriteState(Employer employer, TaxBanditsEmployerSettings settings)
    {
        var signer = WriteSigner(employer, settings, needsPin: false);
        var phone = (string)signer["Phone"];
        var contact = Name(employer.ContactName, S["The employer's contact needs a first and a last name."]);
        var signatory = Name(employer.SignatoryName, S["The person who signs for the employer needs a first and a last name."]);

        contact["Phone"] = phone;
        contact["Email"] = (string)signer["Email"];
        signatory["Phone"] = phone;
        signatory["BusinessMemberType"] = settings.SignerTitle;

        return new JsonObject
        {
            ["IsDefaultBusiness"] = false,
            ["TINDetails"] = new JsonObject { ["Format"] = "PLAIN_TIN", ["TINType"] = "EIN", ["TIN"] = (string)signer["EINorSSN"] },
            ["BusinessNm"] = (string)signer["BusinessNm"],
            ["Email"] = (string)signer["Email"],
            ["Address"] = StateAddress(employer.Address),
            ["ContactDetails"] = contact,
            ["BusinessType"] = settings.BusinessType,
            ["SigningAuthority"] = signatory,
        };
    }

    /// <summary>
    /// Writes an address the way the newer version of the API takes it.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The address.</returns>
    public static JsonObject StateAddress(Address address)
    {
        var written = TaxBanditsText.Address(address);

        return new JsonObject
        {
            ["Address1"] = (string)written["Address1"],
            ["Address2"] = (string)written["Address2"],
            ["City"] = (string)written["City"],
            ["ProvinceOrState"] = (string)written["State"],
            ["ZipCd"] = (string)written["ZipCd"],
            ["Country"] = "US",
        };
    }

    /// <summary>
    /// Writes the employer of a form that names whom to ask.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns>The employer.</returns>
    public JsonObject WriteContact(Employer employer)
    {
        var business = Write(employer);

        Require(!string.IsNullOrWhiteSpace(employer.ContactName), S["The employer has no contact name."]);
        Require(!string.IsNullOrWhiteSpace(employer.ContactEmail), S["The employer has no contact email."]);

        return business;
    }

    /// <summary>
    /// Writes the employer as the payer of a form nobody signs.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns>The employer.</returns>
    public JsonObject Write(Employer employer)
    {
        var ein = TaxBanditsText.Digits(string.IsNullOrWhiteSpace(employer.TaxId)
            ? employer.Registrations.FirstOrDefault(registration => string.Equals(registration.Jurisdiction, UnitedStatesTaxForms.Jurisdiction, StringComparison.OrdinalIgnoreCase))?.AccountId
            : employer.TaxId);
        var phone = TaxBanditsText.Digits(employer.ContactPhone);

        // A number with the country's code.
        phone = phone.Length == 11 && phone[0] == '1' ? phone[1..] : phone;

        Require(ein.Length == 9, S["The employer's tax ID is not an employer identification number of nine digits."]);
        Require(phone.Length == 10, S["The employer's contact phone is not a United States number of ten digits."]);
        Require(
            TaxBanditsText.IsComplete(employer.Address),
            S["The employer's address is not a complete address in the United States, with a two-letter state and a ZIP code."]);

        var tradeName = !string.IsNullOrWhiteSpace(employer.LegalName) && !string.Equals(employer.LegalName.Trim(), employer.Name?.Trim(), StringComparison.OrdinalIgnoreCase) ? employer.Name : null;

        return new JsonObject
        {
            ["BusinessId"] = null,
            ["BusinessNm"] = TaxBanditsText.Fit(employer.PrintedName, 75),
            ["TradeNm"] = TaxBanditsText.Fit(tradeName, 75),
            // TaxBandits ties a reference to the first EIN it came with for good, so a corrected EIN would be refused.
            ["PayerRef"] = null,
            ["IsEIN"] = true,
            ["EINorSSN"] = ein,
            ["Email"] = TaxBanditsText.Fit(employer.ContactEmail, 100),
            ["ContactNm"] = TaxBanditsText.Fit(employer.ContactName, 27),
            ["Phone"] = phone,
            ["IsBusinessTerminated"] = false,
            ["IsForeign"] = false,
            ["USAddress"] = TaxBanditsText.Address(employer.Address),
            ["ForeignAddress"] = null,
        };
    }

    private JsonObject Name(string name, LocalizedString problem)
    {
        var (first, _, last, _) = PersonNames.Split(name);

        Require(string.IsNullOrWhiteSpace(name) || (!string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(last)), problem);

        return new JsonObject { ["FirstNm"] = TaxBanditsText.Fit(first, 20), ["LastNm"] = TaxBanditsText.Fit(last, 20) };
    }

    private void Require(bool met, LocalizedString problem)
    {
        if (!met && !_problems.Contains(problem.Value))
        {
            _problems.Add(problem.Value);
        }
    }
}
