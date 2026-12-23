using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Services;

/// <summary>
/// Sends waivers to people as single-use signing links (Signatures). A waiver signed through such a link is recorded as a
/// waiver signature for the person or record it was sent for, so every link to a waiver is made here. Registered by the
/// Waiver Signing Links feature.
/// </summary>
public interface IWaiverSigningLinkService
{
    /// <summary>
    /// Makes the signature request of a waiver, and its signing link.
    /// </summary>
    /// <remarks>
    /// Like <see cref="CrestApps.OrchardCore.Signatures.Services.ISignatureRequestService.CreateAsync"/>, it saves the
    /// caller's session. The caller checks first that the user may ask for signatures.
    /// </remarks>
    /// <param name="link">The waiver, who it is for and who signs it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The request, with the link's address and token, or why it was refused.</returns>
    Task<SignatureRequestResult> CreateAsync(WaiverSigningLinkCreate link, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the signature requests of a waiver that keep it from being deleted: those that wait for a signature, and those
    /// signed, whose signature belongs to it.
    /// </summary>
    /// <param name="documentId">The id of the waiver document.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The requests, newest first.</returns>
    Task<IReadOnlyList<SignatureRequest>> ListBlockingAsync(string documentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every signature request of a waiver that could still be signed, expired ones included, since a new link
    /// would open those again.
    /// </summary>
    /// <param name="documentId">The id of the waiver document.</param>
    /// <param name="userId">The id of the user who revokes them.</param>
    /// <param name="reason">Why they are revoked.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were revoked.</returns>
    Task<int> RevokeOpenAsync(string documentId, string userId, string reason, CancellationToken cancellationToken = default);
}
