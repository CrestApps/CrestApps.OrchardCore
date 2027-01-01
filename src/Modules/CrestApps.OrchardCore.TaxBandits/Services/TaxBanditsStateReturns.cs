using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// The withholding and unemployment returns of the states that TaxBandits files. Each has its own address in the API, which is also the name
/// of the form here.
/// </summary>
internal static class TaxBanditsStateReturns
{
    /// <summary>
    /// New York's return, which has the unemployment insurance and each employee too. The newer version of the API doesn't
    /// document it, so it goes to the older one.
    /// </summary>
    public const string NewYork = "StateFilings/NYWHUI";

    /// <summary>
    /// Vermont's wage report. Its Department of Labor takes it only once the employer approved TaxBandits there.
    /// </summary>
    public const string VermontWages = Prefix + "vtui";

    /// <summary>
    /// Asks the state to let TaxBandits file for an employer.
    /// </summary>
    public const string RequestAction = "tparequest";

    /// <summary>
    /// Says that the employer approved TaxBandits with the state.
    /// </summary>
    public const string ApproveAction = "tpaapproval";

    private const string Prefix = "statefilings/";
    private const string California = Prefix + "cawhui";

    private static readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["US-AK-TQ01C"] = Prefix + "akui",
        ["US-AL-A1"] = Prefix + "ala1wh",
        ["US-AZ-A1QRT"] = Prefix + "a1qrtwh",
        ["US-CA-DE9"] = California,
        ["US-CT-CT941"] = Prefix + "ct941wh",
        ["US-DC-FR900Q"] = Prefix + "dcfr900qwh",
        ["US-FL-RT6"] = Prefix + "flui",
        ["US-GA-G7"] = Prefix + "g7wh",
        ["US-IA-44095"] = Prefix + "iawh",
        ["US-IL-UI340"] = Prefix + "ilui",
        ["US-ME-941ME"] = Prefix + "me941wh",
        ["US-ME-UC1"] = Prefix + "meui",
        ["US-MN-Quarter"] = Prefix + "mnwh",
        ["US-MN-Year"] = Prefix + "mnwh",
        ["US-NC-NC3"] = Prefix + "nc3annualrecon",
        ["US-NY-NYS45"] = NewYork,
        ["US-OK-Quarter"] = Prefix + "ok10001wh",
        ["US-PA-UC2"] = Prefix + "paui",
        ["US-PA-W3"] = Prefix + "pawh",
        ["US-SC-WH1605"] = Prefix + "scwh",
        ["US-SC-WH1606"] = Prefix + "scwh",
        ["US-VA-VA5"] = Prefix + "va5qwh",
        ["US-VT-C101"] = VermontWages,
        ["US-VT-WHT436"] = Prefix + "vtwh",
    };

    /// <summary>
    /// Gets the name of a state's return at TaxBandits.
    /// </summary>
    /// <param name="form">The code of the form.</param>
    /// <returns>The name, or <see langword="null"/> when it isn't one of them.</returns>
    public static string NameOf(string form)
        => form is null ? null : _names.GetValueOrDefault(form);

    /// <summary>
    /// Gets whether a name is that of a state's return.
    /// </summary>
    /// <param name="formName">The form's name at TaxBandits.</param>
    /// <returns><see langword="true"/> for a state's return.</returns>
    public static bool IsReturn(string formName)
        => formName?.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Gets the name of the list of returns in a call.
    /// </summary>
    /// <param name="formName">The form's name at TaxBandits.</param>
    /// <returns>The list's name.</returns>
    public static string RecordsOf(string formName)
        => formName is NewYork or California ? "StateWhUIRecords"
            : ReportsWages(formName) ? "StateUIRecords"
            : "StateWHRecords";

    /// <summary>
    /// Gets whether a return is for the state's unemployment insurance, with the wages of each employee.
    /// </summary>
    /// <param name="formName">The form's name at TaxBandits.</param>
    /// <returns><see langword="true"/> when it is. New York's, which is mostly of the income tax, doesn't count.</returns>
    public static bool ReportsWages(string formName)
        => IsReturn(formName) && formName.EndsWith("ui", StringComparison.Ordinal);

    /// <summary>
    /// Gets what writes a state's return.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="detail">The pay runs behind the filing.</param>
    /// <param name="options">The choices made for the submission.</param>
    /// <param name="problems">Where to add what is missing or can't be sent.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <returns>The writer.</returns>
    public static TaxBanditsStateFormWriter CreateWriter(PayrollFiling filing, Employer employer, TaxBanditsStateDetail detail, IReadOnlyDictionary<string, string> options, IList<string> problems, IStringLocalizer stringLocalizer)
        => NameOf(filing.Form) switch
        {
            var name when ReportsWages(name) => new TaxBanditsStateWageWriter(filing, employer, detail, options, problems, stringLocalizer),
            NewYork or Prefix + "me941wh" => new TaxBanditsStatePeopleWriter(filing, employer, detail, options, problems, stringLocalizer),
            _ => new TaxBanditsStateReturnWriter(filing, employer, detail, options, problems, stringLocalizer),
        };

    /// <summary>
    /// Gets where a call about a state's return goes, from the API's own address. The newer version tells capital letters
    /// apart, and only the calls about one form name it.
    /// </summary>
    /// <param name="formName">The form's name at TaxBandits.</param>
    /// <param name="action">What to do: 'Create', 'Update', one of the two about Vermont's approval, 'Transmit' or 'Status' with its query.</param>
    /// <returns>The address, relative to that of the older version.</returns>
    public static string AddressOf(string formName, string action)
    {
        var ofForm = action is "Create" or "Update" or RequestAction or ApproveAction;

        return formName == NewYork
            ? ofForm ? $"{NewYork}/{action}" : $"StateFilings/{action}"
            : ofForm ? $"../v2.0.0/{formName}/{action.ToLowerInvariant()}" : $"../v2.0.0/{Prefix}{action}";
    }
}
