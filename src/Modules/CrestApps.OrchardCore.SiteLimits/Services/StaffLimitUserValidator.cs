using CrestApps.OrchardCore.SiteLimits.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.SiteLimits.Services;

/// <summary>
/// Refuses an account that would become one more staff account than the plan has. Accounts that are staff already can always be
/// saved.
/// </summary>
public sealed class StaffLimitUserValidator : IUserValidator<IUser>
{
    private readonly StaffAccounts _staff;
    private readonly ISiteLimitService _limits;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaffLimitUserValidator"/> class.
    /// </summary>
    /// <param name="staff">The staff accounts.</param>
    /// <param name="limits">The limits of the site.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StaffLimitUserValidator(StaffAccounts staff, ISiteLimitService limits, IStringLocalizer<StaffLimitUserValidator> stringLocalizer)
    {
        _staff = staff;
        _limits = limits;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IdentityResult> ValidateAsync(UserManager<IUser> manager, IUser user)
    {
        if (user is not User account)
        {
            return IdentityResult.Success;
        }

        var roles = await _staff.GetRolesAsync();

        if (!_staff.IsStaff(account, roles) || await _staff.IsStoredAsStaffAsync(account, roles))
        {
            return IdentityResult.Success;
        }

        var check = await _limits.CheckAsync(SiteLimitKinds.Staff);

        return check.IsAllowed
            ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityError
            {
                Code = "StaffLimitReached",
                Description = check.IsBusy
                    ? S["Other accounts are being saved right now. Try again."]
                    : S.Plural((int)Math.Min(check.Usage.Limit ?? 0, int.MaxValue), "The plan of this site has 1 staff account, and it is used. Take a role that opens the admin from that account, or ask for a larger plan.", "The plan of this site has {0} staff accounts, and all are used. Take a role that opens the admin from one of them, or ask for a larger plan."),
            });
    }
}
