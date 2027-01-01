using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;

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
            _ => StateOf(form) is null ? null : FormW2,
        };

    /// <summary>
    /// Gets the state whose yearly reconciliation a form is, when TaxBandits files it together with the state's copies of
    /// Forms W-2.
    /// </summary>
    /// <param name="form">The form's stored name, such as US-AL-A3.</param>
    /// <returns>The state's two letters, or <see langword="null"/> for any other form.</returns>
    public static string StateOf(string form)
        => form?.ToUpperInvariant() switch
        {
            "US-AL-A3" => "AL",
            "US-CT-CTW3" => "CT",
            "US-ID-967" => "ID",
            "US-MD-MW508" => "MD",
            "US-WV-IT103" => "WV",
            _ => null,
        };

    /// <summary>
    /// Gets whether a form is a set of statements, one for each person. Nobody signs them, and each has an answer of its
    /// own.
    /// </summary>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsStatements(string formName)
        => formName is Form1099Nec or FormW2;

    /// <summary>
    /// Gets what TaxBandits calls the list of records in its answers.
    /// </summary>
    /// <param name="formName">The form as TaxBandits names it.</param>
    /// <returns>The name.</returns>
    public static string RecordsOf(string formName)
        => formName == Form1099Nec ? "Form1099Records" : $"{formName}Records";

    /// <summary>
    /// Gets whether a filing can go through TaxBandits: one of its forms, and not an amendment, which has a form of its
    /// own.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool CanFile(PayrollFiling filing)
        => filing is not null && NameOf(filing.Form) is not null && string.IsNullOrEmpty(filing.AmendsId) && filing.Year >= FirstYear;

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
