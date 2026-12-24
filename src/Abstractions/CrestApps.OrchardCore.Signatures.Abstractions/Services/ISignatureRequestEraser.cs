using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Removes what a module put on a signature request about a person, such as who a waiver is for, when a personal data
/// erasure removes the request's own. It is called only for a request that was never signed: a signed one is a proof and
/// is kept whole. Register one with <c>AddSignatureRequestEraser</c>, in a feature that is on whenever the module's data
/// is, so the erasure reaches it also while the feature that sends the links is off.
/// </summary>
public interface ISignatureRequestEraser
{
    /// <summary>
    /// Removes the module's personal data from the request, which the caller saves.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task EraseAsync(SignatureRequest request, CancellationToken cancellationToken = default);
}
