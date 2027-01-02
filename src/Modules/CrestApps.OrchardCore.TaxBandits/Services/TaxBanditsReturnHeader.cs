using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes what every signed return starts with: the period, the business and how it is signed, without the PIN.
/// </summary>
internal static class TaxBanditsReturnHeader
{
    /// <summary>
    /// Writes the header.
    /// </summary>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <param name="filing">The filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="settings">What TaxBandits needs to know of it.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <returns>The header.</returns>
    public static JsonObject Write(string formName, PayrollFiling filing, Employer employer, TaxBanditsEmployerSettings settings, IList<string> problems, IStringLocalizer stringLocalizer)
    {
        var header = new JsonObject
        {
            ["ReturnType"] = formName.ToUpperInvariant(),
            ["TaxYr"] = filing.Year.ToString(CultureInfo.InvariantCulture),
        };

        if (filing.Quarter > 0)
        {
            header["Qtr"] = $"Q{filing.Quarter}";
        }

        header["Business"] = new TaxBanditsBusinessWriter(problems, stringLocalizer).WriteSigner(employer, settings);
        header["IsThirdPartyDesignee"] = false;
        header["ThirdPartyDesignee"] = null;
        header["SignatureDetails"] = new JsonObject
        {
            ["SignatureType"] = settings.SignatureMethod == TaxBanditsSignatureMethod.ReportingAgent ? "REPORTING_AGENT" : "ONLINE_SIGN_PIN",
            ["OnlineSignaturePIN"] = null,
            ["ReportingAgentPIN"] = null,
        };

        return header;
    }
}
