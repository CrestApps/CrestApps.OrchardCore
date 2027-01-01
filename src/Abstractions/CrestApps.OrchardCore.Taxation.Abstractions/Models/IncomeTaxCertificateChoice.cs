namespace CrestApps.OrchardCore.Taxation.Models;

/// <summary>
/// A choice of a line of a withholding certificate.
/// </summary>
public sealed class IncomeTaxCertificateChoice
{
    /// <summary>Gets or sets the stored value, which the withholding method reads, such as MarriedSeparate.</summary>
    public string Value { get; set; }

    /// <summary>Gets or sets what people see, in the form's words.</summary>
    public string Label { get; set; }
}
