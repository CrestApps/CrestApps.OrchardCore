using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// A line of a withholding certificate.
/// </summary>
public sealed class IncomeTaxCertificateField
{
    /// <summary>
    /// Gets or sets the stored name, which the withholding method reads, such as Allowances. The elections on file keep their
    /// values by it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>Gets or sets what people see, in the form's words.</summary>
    public string Label { get; set; }

    /// <summary>Gets or sets the kind of value.</summary>
    public ElectionFieldKind Kind { get; set; }

    /// <summary>Gets or sets the choices, for a line with choices.</summary>
    public List<IncomeTaxCertificateChoice> Choices { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the payer enters it, from documents it keeps: the person doesn't see it on their own page.
    /// </summary>
    public bool ByPayer { get; set; }
}
