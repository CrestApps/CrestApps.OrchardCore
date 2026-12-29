using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Decides whether an account's password, external logins and passkeys may sign in on the sign-in page
/// (<see cref="EmailOwnershipLoginFormEvent"/>) while they are held. A password checked without that page is always refused
/// (<see cref="HeldCredentialsUserService"/>).
/// </summary>
internal static class HeldCredentials
{
    /// <summary>
    /// Gets whether someone may end the hold on another person's account: whoever may edit that user, as for the admin's
    /// Edit Password page. Nobody ends their own: a session an e-mailed code began could otherwise let the credentials back
    /// in without its owner confirming which are theirs.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="principal">Who asks.</param>
    /// <param name="account">The account.</param>
    public static async Task<bool> CanReleaseAsync(IAuthorizationService authorizationService, ClaimsPrincipal principal, User account)
        => principal?.Identity?.IsAuthenticated == true &&
            !string.IsNullOrEmpty(account?.UserId) &&
            !string.Equals(principal.FindFirstValue(ClaimTypes.NameIdentifier), account.UserId, StringComparison.Ordinal) &&
            await authorizationService.AuthorizeAsync(principal, UsersPermissions.EditUsers, account);

    /// <summary>
    /// Gets what the owner of an account whose credentials are held does instead of signing in with them. Held credentials
    /// never sign in, whatever else changed on the account: a second factor is no reason to let them, since Orchard Core
    /// asks for none after an external login.
    /// </summary>
    /// <param name="account">The account, whose credentials are held.</param>
    /// <param name="siteService">The site's settings, which can turn local sign-in off.</param>
    /// <param name="eligibility">Who may sign in with a code.</param>
    /// <param name="hasCodePages">Whether the "Sign in with an email code" feature is on (<see cref="EmailCodeSignInPages"/>).
    /// Without it, an account a code would sign in to has to reset its password, or ask an administrator.</param>
    /// <returns>The refusal.</returns>
    public static async Task<HeldCredentialsRefusal> GetRefusalAsync(User account, ISiteService siteService, EmailSignInEligibility eligibility, bool hasCodePages)
        => hasCodePages && await EmailSignInAvailability.IsAvailableAsync(siteService) && await eligibility.AllowsAsync(account)
            ? HeldCredentialsRefusal.SignInWithCode
            : HeldCredentialsRefusal.ResetPassword;
}
