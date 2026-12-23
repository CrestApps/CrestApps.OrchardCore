namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// Whether a signature request still holds what was sent and signed.
/// </summary>
public sealed class SignatureIntegrity
{
    /// <summary>
    /// Gets whether the text of the request is still the text sent and signed: it has the SHA-256 taken when the request
    /// was made, and, once signed, the one in the evidence.
    /// </summary>
    public bool IsDocumentIntact { get; init; }

    /// <summary>
    /// Gets whether the certificate file kept is still the one that was made, or <see langword="null"/> when none is kept
    /// yet.
    /// </summary>
    public bool? IsCertificateIntact { get; init; }

    /// <summary>
    /// Gets whether nothing was found changed.
    /// </summary>
    public bool IsIntact => IsDocumentIntact && IsCertificateIntact != false;
}
