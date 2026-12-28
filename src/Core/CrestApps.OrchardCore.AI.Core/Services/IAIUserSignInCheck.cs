using System.Security.Claims;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Tells whether a person's sign-in still stands. A chat keeps the connection, and with it the user, from when the page
/// was opened, so a role or an account taken away since would otherwise keep working there.
/// </summary>
public interface IAIUserSignInCheck
{
    /// <summary>
    /// Determines whether the account behind a sign-in still exists, is enabled, and has not changed its security stamp
    /// since. Orchard Core changes the stamp when a role is removed, the account is disabled or the password changes.
    /// </summary>
    /// <param name="principal">The user as they signed in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <see langword="false"/> when the user must sign in again. <see langword="true"/> for a visitor, a key, a token and
    /// a service, which have no sign-in to check.
    /// </returns>
    ValueTask<bool> IsCurrentAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
}
