using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Adds to the certificate of a signed document, such as the owner's own facts about the record signed. Register one
/// with <c>AddSignatureCertificateContributor</c>; contributors run after the built-in pages are added, so they can add
/// fields and sections to <see cref="SignatureCertificateContext.Document"/>.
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
