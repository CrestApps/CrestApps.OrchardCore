using CrestApps.OrchardCore.Accounts.Models;
using Microsoft.AspNetCore.Identity;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Events;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Requires two-factor sign-in of the members of an account that asks for it
/// (<see cref="AccountMembersPart.RequireTwoFactor"/>). Orchard Core's two-factor feature then sends a member without a
/// second factor to set one up.
/// </summary>
internal sealed class AccountTwoFactorAuthenticationHandler : ITwoFactorAuthenticationHandler
{
    private readonly UserManager<IUser> _userManager;
    private readonly IAccountMemberService _members;

    public AccountTwoFactorAuthenticationHandler(UserManager<IUser> userManager, IAccountMemberService members)
    {
        _userManager = userManager;
        _members = members;
    }

    public async Task<bool> IsRequiredAsync(IUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var userId = await _userManager.GetUserIdAsync(user);

        if (string.IsNullOrEmpty(userId))
        {
            return false;
        }

        var account = await _members.FindAccountAsync(userId);

        return account is not null && account.TryGet<AccountMembersPart>(out var members) && members.RequireTwoFactor;
    }
}
