using System.Text.Json.Nodes;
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
    public JsonObject WriteSigner(Employer employer, TaxBanditsEmployerSettings settings)
    {
        var business = WriteContact(employer);

        Require(!string.IsNullOrWhiteSpace(employer.SignatoryName), S["The employer has no name of the person who signs."]);
        Require(TaxBanditsBusinessTypes.Allows(settings.BusinessType, settings.SignerTitle), S["Choose the kind of business and the title of the person who signs on the employer's 'TaxBandits' card."]);
        Require(settings.StoredPin.IsSet, S["The employer has no signature PIN on its 'TaxBandits' card."]);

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

    private void Require(bool met, LocalizedString problem)
    {
        if (!met && !_problems.Contains(problem.Value))
        {
            _problems.Add(problem.Value);
        }
    }
}
