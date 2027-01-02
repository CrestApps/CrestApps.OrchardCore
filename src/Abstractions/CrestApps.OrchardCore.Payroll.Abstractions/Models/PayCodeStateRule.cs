using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A state that counts a kind of pay differently from the rest of a tax category, unless the pay code says otherwise.
/// The kind is known by the form box the pay code reports to. A plan with no box of its own, such as health premiums of a
/// cafeteria plan in New Jersey, is said on the pay code.
/// </summary>
public sealed class PayCodeStateRule : CatalogItem
{
    /// <summary>
    /// Gets or sets the state, such as US-PA.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the tax category, such as IncomeTax.
    /// </summary>
    public string Category { get; set; }

    /// <summary>
    /// Gets or sets the form boxes, as pay codes name them, such as W2:12D.
    /// </summary>
    public IList<string> FormBoxes { get; set; } = [];

    /// <summary>
    /// Gets or sets how the state counts the pay.
    /// </summary>
    public PayCodeTaxTreatment Treatment { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule is also for what the employer puts in. An employer's own part of a
    /// retirement plan isn't the salary a state taxes; one to a health savings account can be.
    /// </summary>
    public bool EmployerContributions { get; set; }

    /// <summary>
    /// Gets or sets the first day of the rule, or <see langword="null"/> when it has none.
    /// </summary>
    public DateOnly? FirstDay { get; set; }

    /// <summary>
    /// Gets or sets the last day of the rule, or <see langword="null"/>.
    /// </summary>
    public DateOnly? LastDay { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the rule comes from, in the source register.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets where in the document it is.
    /// </summary>
    public string SourcePage { get; set; }

    /// <summary>
    /// Gets or sets when the record was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the record was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the name of the treatment on a pay code, such as <c>IncomeTax@US-PA</c>.
    /// </summary>
    /// <returns>The name.</returns>
    public string TreatmentKey()
        => $"{Category}@{Jurisdiction}";

    /// <summary>
    /// Gets whether the rule is in effect on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesOn(DateOnly day)
        => (FirstDay is null || FirstDay <= day) && (LastDay is null || LastDay >= day);

    /// <summary>
    /// Gets whether the rule is for a pay code, when the code has no treatment of its own for the state. A memo or a
    /// reimbursement that reports to a box isn't pay.
    /// </summary>
    /// <param name="code">The pay code.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesTo(PayCode code)
    {
        ArgumentNullException.ThrowIfNull(code);

        return (code.Class == PayCodeClass.Deduction || (EmployerContributions && code.Class == PayCodeClass.EmployerContribution))
            && code.GetPayrollSettings().FormBoxes.Any(box => (FormBoxes ?? []).Contains(box, StringComparer.Ordinal));
    }
}
