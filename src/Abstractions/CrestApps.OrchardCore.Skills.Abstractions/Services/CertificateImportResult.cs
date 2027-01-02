using CrestApps.OrchardCore.Skills.Models;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// What became of a certificate of another system.
/// </summary>
public sealed class CertificateImportResult
{
    /// <summary>
    /// Gets or sets the certificate here, or <see langword="null"/> when it was refused.
    /// </summary>
    public CertificationRecord Record { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it was not here before.
    /// </summary>
    public bool Created { get; set; }

    /// <summary>
    /// Gets why the certificate was refused.
    /// </summary>
    public IList<string> Errors { get; } = [];

    /// <summary>
    /// Gets why the original document was refused. The certificate is written without it.
    /// </summary>
    public IList<string> DocumentErrors { get; } = [];

    /// <summary>
    /// Gets a value indicating whether the certificate was written.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
