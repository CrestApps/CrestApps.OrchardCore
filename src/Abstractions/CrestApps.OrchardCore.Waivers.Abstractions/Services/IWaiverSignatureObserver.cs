using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Services;

/// <summary>
/// Told when a waiver document is signed or a signature is withdrawn, such as to let a registration go ahead or to
/// stop a check-in. Register one as a scoped <see cref="IWaiverSignatureObserver"/>.
/// </summary>
public interface IWaiverSignatureObserver
{
    /// <summary>
    /// Called after a signature is recorded.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="document">The document signed.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when the work is done.</returns>
    Task SignedAsync(WaiverSignature signature, WaiverDocument document, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a signature is withdrawn.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="document">The document, or <see langword="null"/> when it was deleted.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when the work is done.</returns>
    Task WithdrawnAsync(WaiverSignature signature, WaiverDocument document, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
