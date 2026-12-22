using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Adds to the certificate of a signed document, such as the owner's own facts about the record signed. Register one
/// with <c>AddSignatureCertificateContributor</c>; contributors run after the built-in pages are added, so they can add
/// fields and sections to <see cref="SignatureCertificateContext.Document"/>. Add, and leave the built-in parts as they are.
/// It can be called more than once for one certificate. What it adds isn't what was signed, so an addition with characters the
/// PDF can't show is left out of the certificate, which says so.
/// </summary>
public interface ISignatureCertificateContributor
{
    /// <summary>
    /// Adds to the certificate.
    /// </summary>
    /// <param name="context">The certificate while it is built.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task ContributeAsync(SignatureCertificateContext context, CancellationToken cancellationToken = default);
}
