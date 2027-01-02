using CrestApps.OrchardCore.Skills.Models;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// A certificate another system issued.
/// </summary>
public sealed class CertificateImport
{
    /// <summary>
    /// Gets or sets the certificate. It names who holds it, the certification, the source, its id there, and who issued it.
    /// </summary>
    public CertificationRecord Record { get; set; }

    /// <summary>
    /// Gets or sets the name of the original document, such as "certificate.pdf".
    /// </summary>
    public string DocumentName { get; set; }

    /// <summary>
    /// Gets or sets the original document, which is kept as a private copy, or <see langword="null"/> to leave the copy as
    /// it is.
    /// </summary>
    public byte[] Document { get; set; }
}
