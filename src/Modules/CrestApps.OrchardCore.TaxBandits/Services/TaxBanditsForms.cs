using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// The payroll forms TaxBandits files, and what both sides call them.
/// </summary>
internal static class TaxBanditsForms
{
    /// <summary>
    /// The form of each contractor.
    /// </summary>
    public const string Form1099Nec = "Form1099NEC";

    /// <summary>
    /// The form of each employee.
    /// </summary>
    public const string FormW2 = "FormW2";

    /// <summary>
    /// The correction of Form 941.
    /// </summary>
    public const string Form941X = "Form941X";

    /// <summary>
    /// The correction of Form W-2.
    /// </summary>
    public const string FormW2C = "FormW2C";

    /// <summary>
    /// The correction of Form 1099-NEC.
    /// </summary>
    public const string Form1099NecCorrection = "Form1099NecCorrection";

    private static readonly Dictionary<string, string> _stateForms = new(StringComparer.Ordinal)
    {
        ["AL"] = "US-AL-A3",
        ["CT"] = "US-CT-CTW3",
        ["ID"] = "US-ID-967",
        ["MD"] = "US-MD-MW508",
        ["WV"] = "US-WV-IT103",
    };

    /// <summary>
    /// The states TaxBandits sends copies of Forms W-2 without a yearly form of the state. It sends California and New York
    /// none, and the others with an income tax take theirs with the form <see cref="StateOf"/> names.
    /// </summary>
    public static readonly IReadOnlyList<string> CopyStates =
    [
        "AR", "AZ", "CO", "DC", "DE", "GA", "HI", "IA", "IL", "IN", "KS", "KY", "LA", "MA", "ME", "MI", "MN", "MO",
        "MS", "MT", "NC", "ND", "NE", "NJ", "NM", "OH", "OK", "OR", "PA", "RI", "SC", "UT", "VA", "VT", "WI",
    ];

    /// <summary>
    /// The states TaxBandits sends corrections of their copies. It takes those of other states and sends them nowhere.
    /// </summary>
    public static readonly IReadOnlyList<string> CorrectionStates =
    [
        "AZ", "DC", "GA", "HI", "IL", "MN", "MS", "MT", "NC", "ND", "OH", "OK", "PA", "RI", "SC", "UT", "VA", "WI",
    ];

    /// <summary>
    /// The states TaxBandits sends copies of Forms 1099-NEC, and corrections of them. The others ask for none when no state
    /// tax was withheld.
    /// </summary>
    public static readonly IReadOnlyList<string> ContractorStates = [.. CopyStates.Concat(["AL", "CA", "CT", "ID", "MD", "WV"]).Order(StringComparer.Ordinal)];

    // The API's oldest year.
    private const int FirstYear = 2024;

    /// <summary>
    /// Gets the form as TaxBandits names it, such as <c>Form941</c>.
    /// </summary>
    /// <param name="form">The form's stored name, such as US-941.</param>
    /// <returns>The name, or <see langword="null"/> when TaxBandits doesn't file it.</returns>
    public static string NameOf(string form)
        => form?.ToUpperInvariant() switch
        {
            UnitedStatesTaxForms.Form940 => "Form940",
            UnitedStatesTaxForms.Form941 => "Form941",
            UnitedStatesTaxForms.Form943 => "Form943",
            UnitedStatesTaxForms.Form944 => "Form944",
            UnitedStatesTaxForms.Form945 => "Form945",
            UnitedStatesTaxForms.Form1099Nec => Form1099Nec,
            UnitedStatesTaxForms.FormW2 => FormW2,
            _ => StateOf(form) is null ? TaxBanditsStateReturns.NameOf(form) : FormW2,
        };

    /// <summary>
    /// Gets the form a filing goes on, as TaxBandits names it. An amended filing goes on the form that corrects.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <returns>The name, or <see langword="null"/> when TaxBandits doesn't file it.</returns>
    public static string NameOf(PayrollFiling filing)
        => string.IsNullOrEmpty(filing.AmendsId)
            ? NameOf(filing.Form)
            : filing.Form?.ToUpperInvariant() switch
            {
                UnitedStatesTaxForms.Form941 => Form941X,
                UnitedStatesTaxForms.FormW2 => FormW2C,
                UnitedStatesTaxForms.Form1099Nec => Form1099NecCorrection,
                _ => null,
            };

    /// <summary>
    /// Gets the state whose yearly reconciliation a form is, when TaxBandits files it together with the state's copies of
    /// Forms W-2.
    /// </summary>
    /// <param name="form">The form's stored name, such as US-AL-A3.</param>
    /// <returns>The state's two letters, or <see langword="null"/> for any other form.</returns>
    public static string StateOf(string form)
        => form is null ? null : _stateForms.FirstOrDefault(pair => string.Equals(pair.Value, form, StringComparison.OrdinalIgnoreCase)).Key;

    /// <summary>
    /// Gets the yearly form that goes with a state's copies of Forms W-2.
    /// </summary>
    /// <param name="state">The state's two letters.</param>
    /// <returns>The form's stored name, or <see langword="null"/> when TaxBandits files none.</returns>
    public static string FormOf(string state)
        => _stateForms.GetValueOrDefault(state);

    /// <summary>
    /// Gets whether a filing is the year's Forms 1099-NEC, corrected or not.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsContractors(PayrollFiling filing)
        => string.Equals(filing?.Form, UnitedStatesTaxForms.Form1099Nec, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets whether a state gets copies of a filing's Forms W-2 or 1099-NEC, or corrections of them, apart from a form of its own.
    /// </summary>
    /// <param name="state">The state's two letters.</param>
    /// <param name="filing">The filing.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool SendsTo(string state, PayrollFiling filing)
        => (IsContractors(filing) ? ContractorStates : string.IsNullOrEmpty(filing.AmendsId) ? CopyStates : CorrectionStates).Contains(state);

    /// <summary>
    /// Lists the states with an amount on a filing's Forms W-2 or 1099-NEC, whether TaxBandits sends them copies or not.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <returns>The states' two letters, or none when the filing is another form.</returns>
    public static IReadOnlyList<string> StatesOf(PayrollFiling filing)
        => (!IsContractors(filing) && !string.Equals(filing?.Form, UnitedStatesTaxForms.FormW2, StringComparison.OrdinalIgnoreCase)) || !string.IsNullOrEmpty(filing.AmendsId) || !CanFile(filing)
            ? []
            : [.. filing.People
                .SelectMany(person => person.JurisdictionAmounts)
                .Where(amount => amount.Wages != 0 || amount.Tax != 0)
                .Select(amount => amount.Region?.ToUpperInvariant())
                .Where(region => region is { Length: 5 } && region.StartsWith("US-", StringComparison.Ordinal))
                .Select(region => region[3..])
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)];

    /// <summary>
    /// Gets whether a document can go through TaxBandits: a filing, or a state's copies of its statements.
    /// </summary>
    /// <param name="target">The document.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool CanFile(EFileTarget target)
        => target?.Document is TaxBanditsStateCopies || CanFile(target?.Document as PayrollFiling);

    /// <summary>
    /// Gets whether a form is a set of statements, one for each person. Nobody signs them, and each has an answer of its
    /// own.
    /// </summary>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsStatements(string formName)
        => formName is Form1099Nec or Form1099NecCorrection or FormW2 or FormW2C;

    /// <summary>
    /// Gets what TaxBandits calls the list of records in its answers.
    /// </summary>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <returns>The name.</returns>
    public static string RecordsOf(string formName)
        => formName is Form1099Nec or Form1099NecCorrection
            ? "Form1099Records"
            : TaxBanditsStateReturns.IsReturn(formName) ? TaxBanditsStateReturns.RecordsOf(formName) : $"{formName}Records";

    /// <summary>
    /// Gets whether a filing can go through TaxBandits: one of its forms, or an amendment of one whose correction
    /// it takes.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool CanFile(PayrollFiling filing)
        => filing is not null && NameOf(filing) is not null && filing.Year >= FirstYear;

    /// <summary>
    /// Gets the lines with the balance due and the overpayment of a form.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <returns>The two amounts.</returns>
    public static (decimal Due, decimal Overpaid) BalanceOf(PayrollFiling filing)
    {
        if (StateOf(filing.Form) is { } state)
        {
            // Alabama alone asks what becomes of an overpayment, and only from 100: a smaller one is always a credit.
            return (0, state == "AL" && -filing.Boxes.GetValueOrDefault("3") is var more and >= 100 ? more : 0);
        }

        if (TaxBanditsStateReturns.IsReturn(NameOf(filing.Form)))
        {
            // The other states take no overpayment, or don't ask what becomes of it.
            return (0, Math.Max(0, filing.Form.ToUpperInvariant() switch
            {
                "US-DC-FR900Q" => filing.Boxes.GetValueOrDefault("4"),
                "US-MN-QUARTER" or "US-MN-YEAR" => -filing.Boxes.GetValueOrDefault("5"),
                "US-NY-NYS45" => filing.Boxes.GetValueOrDefault("21"),
                _ => 0,
            }));
        }

        var (due, overpaid) = NameOf(filing.Form) switch
        {
            "Form943" => ("15", "16a"),
            "Form944" => ("11", "12a"),
            "Form945" => ("5", "6"),
            _ => ("14", "15"),
        };

        return (filing.Boxes.GetValueOrDefault(due), filing.Boxes.GetValueOrDefault(overpaid));
    }
}
