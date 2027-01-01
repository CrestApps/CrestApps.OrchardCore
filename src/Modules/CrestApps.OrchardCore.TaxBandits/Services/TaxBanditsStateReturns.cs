namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// The withholding returns of the states that TaxBandits files. Each has its own address in the API, which is also the name
/// of the form here.
/// </summary>
internal static class TaxBanditsStateReturns
{
    /// <summary>
    /// New York's return, which has the unemployment insurance and each employee too. The newer version of the API doesn't
    /// document it, so it goes to the older one.
    /// </summary>
    public const string NewYork = "StateFilings/NYWHUI";

    private const string Prefix = "statefilings/";

    private static readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["US-AL-A1"] = Prefix + "ala1wh",
        ["US-AZ-A1QRT"] = Prefix + "a1qrtwh",
        ["US-CT-CT941"] = Prefix + "ct941wh",
        ["US-DC-FR900Q"] = Prefix + "dcfr900qwh",
        ["US-GA-G7"] = Prefix + "g7wh",
        ["US-IA-44095"] = Prefix + "iawh",
        ["US-ME-941ME"] = Prefix + "me941wh",
        ["US-MN-Quarter"] = Prefix + "mnwh",
        ["US-MN-Year"] = Prefix + "mnwh",
        ["US-NC-NC3"] = Prefix + "nc3annualrecon",
        ["US-NY-NYS45"] = NewYork,
        ["US-OK-Quarter"] = Prefix + "ok10001wh",
        ["US-PA-W3"] = Prefix + "pawh",
        ["US-SC-WH1605"] = Prefix + "scwh",
        ["US-SC-WH1606"] = Prefix + "scwh",
        ["US-VA-VA5"] = Prefix + "va5qwh",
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
        => formName == NewYork ? "StateWhUIRecords" : "StateWHRecords";

    /// <summary>
    /// Gets where a call about a state's return goes, from the API's own address. The newer version tells capital letters
    /// apart, and only the calls about one form name it.
    /// </summary>
    /// <param name="formName">The form's name at TaxBandits.</param>
    /// <param name="action">What to do: 'Create', 'Update', 'Transmit' or 'Status' with its query.</param>
    /// <returns>The address, relative to that of the older version.</returns>
    public static string AddressOf(string formName, string action)
    {
        var ofForm = action is "Create" or "Update";

        return formName == NewYork
            ? ofForm ? $"{NewYork}/{action}" : $"StateFilings/{action}"
            : ofForm ? $"../v2.0.0/{formName}/{action.ToLowerInvariant()}" : $"../v2.0.0/{Prefix}{action}";
    }
}
