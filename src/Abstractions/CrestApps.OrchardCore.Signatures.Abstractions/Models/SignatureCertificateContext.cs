using CrestApps.OrchardCore.BusinessDocuments.Models;

namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// The certificate of a signed document while it is built: the request and the business document rendered as its PDF.
/// </summary>
public sealed class SignatureCertificateContext
{
    /// <summary>
    /// Gets the signed request.
    /// </summary>
    public SignatureRequest Request { get; init; }

    /// <summary>
    /// Gets the business document a contributor adds fields and sections to.
    /// </summary>
    public BusinessDocument Document { get; init; }
}
