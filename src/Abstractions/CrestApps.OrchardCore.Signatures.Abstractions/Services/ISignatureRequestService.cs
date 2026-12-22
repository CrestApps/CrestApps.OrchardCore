using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Asks people to sign the documents of any record through a signing link that needs no sign-in, and records their
/// answer. Every request goes through it, so the rules, the evidence, the certificate and the
/// <see cref="ISignatureObserver"/>s always run.
/// </summary>
public interface ISignatureRequestService
{
    /// <summary>
    /// Makes a signature request and its signing link, and e-mails the link when asked.
    /// </summary>
    /// <remarks>
    /// The request is saved before the link is e-mailed and the observers are told, so the caller's session is saved too:
    /// make every change that belongs with the request before the call. A link that could not be e-mailed is still in the
    /// result, with <see cref="SignatureRequestResult.EmailSent"/> unset.
    /// </remarks>
    /// <param name="request">What to sign and who signs it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The request, with the link's address and token, or why it was refused.</returns>
    Task<SignatureRequestResult> CreateAsync(SignatureRequestCreate request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a request by its id.
    /// </summary>
    /// <param name="requestId">The request's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The request, or <see langword="null"/>.</returns>
    Task<SignatureRequest> FindAsync(string requestId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a signing link: the request it names and what it opens. It never changes the request.
    /// </summary>
    /// <param name="token">The link's token.</param>
    /// <param name="visitor">Who opens the link, so a link for another person is <see cref="SignatureLinkState.WrongPerson"/>;
    /// only the user fields are read. <see langword="null"/> when no one is signed in.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The request and the link's state.</returns>
    Task<SignatureLink> OpenAsync(string token, SignatureSubmission visitor = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Signs the request a link names, once: records the evidence, stores the certificate and tells the observers. The
    /// signature is saved first: a certificate that can't be made or an observer that fails is tried again later, and never
    /// loses the signature.
    /// </summary>
    /// <param name="token">The link's token.</param>
    /// <param name="submission">What the person gave.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The signed request, or why it was refused, with the link's state.</returns>
    Task<SignatureRequestResult> SignAsync(string token, SignatureSubmission submission, CancellationToken cancellationToken = default);

    /// <summary>
    /// Declines the request a link names, with the reason the person gave, if any.
    /// </summary>
    /// <param name="token">The link's token.</param>
    /// <param name="reason">Why the person declines.</param>
    /// <param name="submission">Who declines, for the same checks as signing; only the user fields are read.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The declined request, or why it was refused.</returns>
    Task<SignatureRequestResult> DeclineAsync(string token, string reason, SignatureSubmission submission = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes a request that waits for a signature, or that expired, so its link stops working and no new one can be made.
    /// </summary>
    /// <param name="requestId">The request's id.</param>
    /// <param name="userId">The id of the user who revokes it.</param>
    /// <param name="reason">Why it is revoked.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The revoked request, or why it was refused.</returns>
    Task<SignatureRequestResult> RevokeAsync(string requestId, string userId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a new signing link for a request that waits for a signature or expired; the earlier link stops working and
    /// the time to sign starts again, as long as the request's first link worked. E-mails it when asked.
    /// </summary>
    /// <param name="requestId">The request's id.</param>
    /// <param name="sendEmail">Whether to e-mail the new link to the signer.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The request, with the new link's address and token, or why it was refused.</returns>
    Task<SignatureRequestResult> RenewLinkAsync(string requestId, bool sendEmail, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the requests of a record, newest first.
    /// </summary>
    /// <param name="owner">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The requests.</returns>
    Task<IReadOnlyList<SignatureRequest>> ListForOwnerAsync(RecordRef owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a closed request with its evidence and its signed copy, for a module that keeps its records a set time and
    /// whose time is over. Nothing can prove the signature afterwards. The request is deleted in the caller's unit of
    /// work, which the caller saves. The file of the signed copy goes at once: when the caller doesn't save, a download
    /// makes it again from the evidence.
    /// </summary>
    /// <param name="requestId">The id of the request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was deleted: <see langword="false"/> when it doesn't exist or still waits for a signature.</returns>
    Task<bool> DeleteAsync(string requestId, CancellationToken cancellationToken = default);
}
