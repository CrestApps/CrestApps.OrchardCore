using Microsoft.AspNetCore.Mvc;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Core.Services;

/// <summary>
/// Records that a user proved they control their address, for a module that runs a round trip to the mailbox of its
/// own, such as the Customers module's guest-order claim link. The Users module's "Confirm email ownership" feature
/// provides it, with the same rules as its "Confirm it's you" pages and a password reset: a first proof keeps only the
/// credential the request showed, removes the rest (external logins and passkeys nobody proved are the owner's),
/// rotates the security stamp, ends every earlier sign-in and records the address as proved (see
/// <see cref="UserEmailOwnership"/> and <see cref="UserCredentialsProof"/>), all in one update.
/// </summary>
public interface IEmailOwnershipRecorder
{
    /// <summary>
    /// Records that <paramref name="account"/> proved they control their address now. Call it only once the round trip
    /// is done: the request carries what was sent to the address, for this account and this address.
    /// </summary>
    /// <param name="account">The account whose address the round trip proved.</param>
    /// <param name="passwordShown">Whether the same request showed the account's password, which is then kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What recording the proof did. After a first proof (<see cref="EmailProofResult.CredentialsRemoved"/> or
    /// <see cref="EmailProofResult.SignInsEnded"/>) the current browser's sign-in ended too and must be issued again.</returns>
    Task<EmailProofResult> RecordAsync(User account, bool passwordShown, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks the login policies (<see cref="ILoginFormEvent.ValidatingLoginAsync"/>: Orchard Core's disabled, moderated and
    /// unconfirmed-address checks, Tenant Hierarchy's linked users, and any other) whether <paramref name="account"/> may
    /// sign in once its address is proved, as every proof flow does before it records the proof and signs the browser in
    /// again. Call it before <see cref="RecordAsync"/>, so a refusal changes nothing.
    /// </summary>
    /// <param name="account">The account a round trip is about to prove.</param>
    /// <param name="loginFormEvents">The login form event handlers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first refusal, or <see langword="null"/>.</returns>
    Task<IActionResult> ValidateLoginAsProvedAsync(User account, IEnumerable<ILoginFormEvent> loginFormEvents, CancellationToken cancellationToken = default);
}
