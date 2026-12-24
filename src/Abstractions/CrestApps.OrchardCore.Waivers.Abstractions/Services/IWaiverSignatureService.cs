using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Services;

/// <summary>
/// Records and withdraws signatures of waiver documents. Every signature goes through it, so the rules and the
/// <see cref="IWaiverSignatureObserver"/>s always run.
/// </summary>
public interface IWaiverSignatureService
{
    /// <summary>
    /// Records a signature of the current version of a document. The caller checks first that the signer may sign for
    /// the person, with <see cref="CanSignForAsync"/>. A signature made through a signing link is recorded once: asked again
    /// for the same <see cref="WaiverSignRequest.SignatureRequestId"/>, it returns the signature recorded before.
    /// </summary>
    /// <param name="request">The signature.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The signature recorded, or why it was refused.</returns>
    Task<WaiverSignResult> SignAsync(WaiverSignRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Withdraws a signature, such as a consent a person takes back. The record stays.
    /// </summary>
    /// <param name="signatureId">The signature's id.</param>
    /// <param name="userId">The id of the user who withdraws it.</param>
    /// <param name="reason">Why it is withdrawn.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The signature withdrawn, or <see langword="null"/> when it is not found or was withdrawn already.</returns>
    Task<WaiverSignature> WithdrawAsync(string signatureId, string userId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may sign for a person: themself, a dependent they added, or a party they may act for through
    /// the party membership of its kind (a module that keeps people registers who may act for them).
    /// </summary>
    /// <param name="userId">The user's id.</param>
    /// <param name="party">The person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the user may sign for the person.</returns>
    Task<bool> CanSignForAsync(string userId, PartyRef party, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the dependents a user signed for, with the name they were last signed for by.
    /// </summary>
    /// <param name="userId">The user's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The dependents and their names, by name.</returns>
    Task<IReadOnlyList<PartyOption>> GetDependentsAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the signatures given for a person, newest first, withdrawn ones included.
    /// </summary>
    /// <param name="party">The person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The signatures.</returns>
    Task<IReadOnlyList<WaiverSignature>> ListForAsync(PartyRef party, CancellationToken cancellationToken = default);
}
