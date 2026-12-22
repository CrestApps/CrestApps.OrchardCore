using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Renders and keeps the certificate of a signed document: a PDF of the document and a page of the evidence, kept as an
/// encrypted attachment of the signature request.
/// </summary>
public interface ISignatureCertificateService
{
    /// <summary>
    /// Renders the certificate of a signed request.
    /// </summary>
    /// <param name="request">The signed request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The PDF, or <see langword="null"/> when the request is not signed, its text is no longer the text signed,
    /// or PDFs can't be rendered.</returns>
    Task<SignatureCertificate> RenderAsync(SignatureRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renders the certificate of a signed request, keeps it as an attachment of the request, and sets its id and SHA-256
    /// on the request, which the caller saves.
    /// </summary>
    /// <param name="request">The signed request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The id of the attachment, or <see langword="null"/> when it could not be kept.</returns>
    Task<string> StoreAsync(SignatureRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the certificate kept for a signed request, or renders it again when none was kept or the file kept is no
    /// longer the one made.
    /// </summary>
    /// <param name="request">The signed request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The PDF, or <see langword="null"/>.</returns>
    Task<SignatureCertificate> GetAsync(SignatureRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks that a request still holds what was sent and signed: its text against the SHA-256 taken when it was sent
    /// and the one in the evidence, and the certificate file against its own SHA-256.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What still holds.</returns>
    Task<SignatureIntegrity> VerifyAsync(SignatureRequest request, CancellationToken cancellationToken = default);
}
