using CrestApps.OrchardCore.Users.Core.Services;
using OrchardCore.Settings;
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
    /// Gets whether the account's credentials may sign in.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="siteService">The site's settings, which can turn local sign-in off.</param>
    /// <param name="eligibility">Who may sign in with a code.</param>
    /// <returns>The refusal, or <see cref="HeldCredentialsRefusal.None"/>.</returns>
    public static async Task<HeldCredentialsRefusal> GetRefusalAsync(User account, ISiteService siteService, EmailSignInEligibility eligibility)
    {
        if (!UserCredentialsProof.AreUnprovedCredentialsHeld(account))
        {
            return HeldCredentialsRefusal.None;
        }

        var codeSignInAvailable = await EmailSignInAvailability.IsAvailableAsync(siteService);

        if (codeSignInAvailable && await eligibility.AllowsAsync(account))
        {
            return HeldCredentialsRefusal.SignInWithCode;
        }

        return !codeSignInAvailable || await eligibility.HoldsARoleKeptFromCodeSignInAsync(account)
            ? HeldCredentialsRefusal.ResetPassword
            : HeldCredentialsRefusal.None;
    }
}
