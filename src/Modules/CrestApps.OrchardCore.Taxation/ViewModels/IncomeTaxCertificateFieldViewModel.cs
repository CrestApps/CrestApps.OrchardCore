using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// A line of a withholding certificate, as it is edited.
/// </summary>
public class IncomeTaxCertificateFieldViewModel
{
    public string Name { get; set; }

    public string Label { get; set; }

    public ElectionFieldKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the choices, one a line: the stored value, an equals sign and the label.
    /// </summary>
    public string Choices { get; set; }

    public bool ByPayer { get; set; }
}
