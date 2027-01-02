using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Tells whether a passkey is the only second factor of an account that uses two-factor sign-in. A password reset from the
/// e-mailed link leaves such an account its passkey and its hold (<see cref="EmailOwnershipPasswordResetEvents"/>), and the
/// notice sends its owner to an administrator (<see cref="PasswordResetPage"/>).
/// </summary>
public sealed class PasskeySecondFactor
{
    private readonly UserManager<IUser> _userManager;
    private readonly TwoFactorOptions _twoFactorOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="PasskeySecondFactor"/> class.
    /// </summary>
    /// <param name="userManager">The user manager, which knows the methods an account can use.</param>
    /// <param name="twoFactorOptions">The two-factor methods the site offers.</param>
    public PasskeySecondFactor(
        UserManager<IUser> userManager,
        IOptions<TwoFactorOptions> twoFactorOptions)
    {
        _userManager = userManager;
        _twoFactorOptions = twoFactorOptions.Value;
    }

    /// <summary>
    /// Whether the account uses two-factor sign-in with a passkey as its only method. The methods are counted as Orchard Core
    /// counts them when a user removes one, with the address confirmed, as the reset leaves it.
    /// </summary>
    /// <param name="account">The account.</param>
    public async Task<bool> IsTheOnlyOneAsync(User account)
    {
        if (!UserCredentialsProof.HasPasskeys(account) || !await _userManager.GetTwoFactorEnabledAsync(account))
        {
            return false;
        }

        var emailConfirmed = account.EmailConfirmed;
        account.EmailConfirmed = true;

        try
        {
            return (await _userManager.GetValidTwoFactorProvidersAsync(account)).Intersect(_twoFactorOptions.Providers).ToArray() is [UserConstants.PasskeyTwoFactorProvider];
        }
        finally
        {
            account.EmailConfirmed = emailConfirmed;
        }
    }
}
