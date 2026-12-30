using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// An amount a person typed on a draft filing in place of what the form worked out, with who did and why.
/// </summary>
public sealed class PayrollFilingCorrection
{
    /// <summary>Gets or sets the pay profile of the person whose statement it is on, or <see langword="null"/> for the filing.</summary>
    public string ProfileId { get; set; }

    /// <summary>Gets or sets the jurisdiction of the statement, for a form with a statement per jurisdiction.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the box or line.</summary>
    public string Box { get; set; }

    /// <summary>Gets or sets the amount.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets why it was typed.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets who typed it.</summary>
    public string EnteredBy { get; set; }

    /// <summary>Gets or sets when it was typed.</summary>
    public DateTime EnteredUtc { get; set; }
}
