using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Reacts to what happens to signature requests, such as the owner of a waiver recording the signature, a workflow
/// starting or the timeline getting an entry. Register one with <c>AddSignatureObserver</c>. An owner checks
/// <see cref="SignatureRequest.Owner"/> and ignores the requests of other kinds.
/// </summary>
/// <remarks>
/// Each method runs after the change is saved, in a service scope of its own whose session is saved when the method
/// returns. What each observer still has to be told is saved together with the change, so an observer that throws, or
/// whose own writes fail, is told again later by a background task, and never undoes the answer or holds up the others.
/// Throw to be told again. An observer can therefore be told the same thing twice (the site stopped between its writes
/// and the note that it was told), so one whose work must happen once checks for it, such as by the request's id.
/// </remarks>
public interface ISignatureObserver
{
    /// <summary>
    /// Gets whether the observer is told after the response is sent, for work the signer should not wait for, such as
    /// running workflows. The others are told before the signing page answers.
    /// </summary>
    bool RunsAfterResponse => false;

    /// <summary>
    /// Called when a request is made or its link is made again.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="signUrl">The address of the new signing link, or <see langword="null"/> when the observer is told
    /// late and the link no longer works. Never keep it or write it to a log.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task RequestedAsync(SignatureRequest request, string signUrl, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when the person signed.
    /// </summary>
    /// <param name="request">The signed request, with its evidence.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when the person declined to sign.
    /// </summary>
    /// <param name="request">The declined request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task DeclinedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a request was revoked.
    /// </summary>
    /// <param name="request">The revoked request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task RevokedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
