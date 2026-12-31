namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A state that counts a kind of pay differently from the rest of a tax category, unless the pay code says otherwise.
/// The kind is known by the W-2 box the pay code reports to.
/// </summary>
/// <param name="Jurisdiction">The state, such as US-PA.</param>
/// <param name="Category">The tax category.</param>
/// <param name="FormBoxes">The boxes, as pay codes name them.</param>
/// <param name="Treatment">How the state counts it.</param>
/// <param name="SourceId">The official document that says so, in the source register of the tax rules.</param>
/// <param name="SourcePage">Where in the document.</param>
public sealed record PayCodeStateTreatment(string Jurisdiction, string Category, IReadOnlyList<string> FormBoxes, PayCodeTaxTreatment Treatment, string SourceId, string SourcePage)
{
    /// <summary>
    /// Gets the name of the treatment on a pay code, such as <c>IncomeTax@US-PA</c>.
    /// </summary>
    public string Key
        => $"{Category}@{Jurisdiction}";

    /// <summary>
    /// Gets the differences that ship. A plan with no box of its own, such as health premiums of a cafeteria plan in New
    /// Jersey, is said on the pay code.
    /// </summary>
    public static IReadOnlyList<PayCodeStateTreatment> All { get; } =
    [
        new("US-CA", "IncomeTax", ["W2:12W"], PayCodeTaxTreatment.Taxed, "us-ca-de231tp", "9"),
        new("US-CA", "Unemployment", ["W2:12W"], PayCodeTaxTreatment.Taxed, "us-ca-de231tp", "9"),
        new("US-NJ", "IncomeTax", ["W2:12E", "W2:12F", "W2:12G", "W2:12H", "W2:12S"], PayCodeTaxTreatment.Taxed, "us-nj-njwt-2025", "6-7"),
        new("US-NJ", "IncomeTax", ["W2:10"], PayCodeTaxTreatment.Taxed, "us-nj-njwt-2025", "16"),
        new("US-OH-MUNI", "IncomeTax", ["W2:12D", "W2:12E", "W2:12F", "W2:12G", "W2:12H", "W2:12S"], PayCodeTaxTreatment.Taxed, "us-oh-orc-718-01", "1"),
        new("US-PA", "IncomeTax", ["W2:12D", "W2:12E", "W2:12F", "W2:12G", "W2:12H", "W2:12S"], PayCodeTaxTreatment.Taxed, "us-pa-rev415", "8"),
        new("US-PA", "IncomeTax", ["W2:10"], PayCodeTaxTreatment.Taxed, "us-pa-pitguide-compensation", "32"),
    ];

    /// <summary>
    /// Gets the differences for a pay code.
    /// </summary>
    /// <param name="code">The pay code.</param>
    /// <returns>The differences that apply when the code has no treatment of its own for the state.</returns>
    public static IEnumerable<PayCodeStateTreatment> For(PayCode code)
    {
        ArgumentNullException.ThrowIfNull(code);

        // A memo or a reimbursement that reports to a box isn't pay; an employer's own part of a retirement plan isn't
        // the salary the states tax.
        return code.Class is PayCodeClass.Deduction or PayCodeClass.EmployerContribution
            ? All.Where(difference => (code.Class == PayCodeClass.Deduction || difference.FormBoxes.Contains("W2:12W"))
                && code.GetPayrollSettings().FormBoxes.Any(box => difference.FormBoxes.Contains(box, StringComparer.Ordinal)))
            : [];
    }
}
