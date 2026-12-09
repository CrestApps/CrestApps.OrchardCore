using System.Security.Claims;
using CrestApps.OrchardCore.Emails;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Consent.Core;

/// <summary>
/// The proof that an e-mail address belongs to the signed-in person: it is their account's e-mail, and the account has
/// confirmed it. A sign-up or a preference change made with this proof needs no confirmation e-mail.
/// </summary>
public static class AccountEmails
{
    /// <summary>
    /// Returns the e-mail of the signed-in user's account, normalized, when the account has confirmed it.
    /// </summary>
    /// <param name="services">The request's services; the Users feature may be off, and then no account proves anything.</param>
    /// <param name="user">The signed-in user.</param>
    /// <returns>The confirmed address, or <see langword="null"/> when nobody is signed in, the account has no e-mail or has not confirmed it.</returns>
    public static async Task<string> GetConfirmedAsync(IServiceProvider services, ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (user?.Identity?.IsAuthenticated != true
            || services.GetService<UserManager<IUser>>() is not { } userManager
            || await userManager.GetUserAsync(user) is not { } account
            || !await userManager.IsEmailConfirmedAsync(account))
        {
            return null;
        }

        return EmailAddresses.Normalize(await userManager.GetEmailAsync(account));
    }

    /// <summary>
    /// Returns whether an address is the signed-in user's confirmed account e-mail.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="user">The signed-in user.</param>
    /// <param name="email">The address, as it was typed.</param>
    /// <returns><see langword="true"/> when the account proves the address.</returns>
    public static async Task<bool> IsConfirmedAsync(IServiceProvider services, ClaimsPrincipal user, string email)
    {
        ArgumentNullException.ThrowIfNull(services);

        var normalized = EmailAddresses.Normalize(email);

        return normalized is not null
            && string.Equals(await GetConfirmedAsync(services, user), normalized, StringComparison.Ordinal);
    }
}
