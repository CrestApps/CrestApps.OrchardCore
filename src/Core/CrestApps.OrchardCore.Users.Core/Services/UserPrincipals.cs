using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Core.Services;

/// <summary>
/// Builds the claims principal of a user who isn't signed in to this request, to check what that person may do: who set
/// up a rule that runs at night, who wrote an email, or the site's super user for work nobody asked for. Register it
/// with <c>AddUserPrincipals()</c>.
/// </summary>
public sealed class UserPrincipals
{
    private readonly ISiteService _siteService;
    private readonly UserManager<IUser> _users;
    private readonly IUserClaimsPrincipalFactory<IUser> _principals;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserPrincipals"/> class.
    /// </summary>
    /// <param name="siteService">The site, which names its super user.</param>
    /// <param name="users">The users, or <see langword="null"/> when the Users feature is off.</param>
    /// <param name="principals">The factory of principals, or <see langword="null"/> when the Users feature is off.</param>
    public UserPrincipals(ISiteService siteService, UserManager<IUser> users = null, IUserClaimsPrincipalFactory<IUser> principals = null)
    {
        _siteService = siteService;
        _users = users;
        _principals = principals;
    }

    /// <summary>
    /// Builds the principal of a user, with their roles and claims as they are now.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <returns>The principal, or <see langword="null"/> when there is no such user or the Users feature is off.</returns>
    public async Task<ClaimsPrincipal> FindAsync(string userId)
        => await FindUserAsync(userId) is { } user ? await _principals.CreateAsync(user) : null;

    /// <summary>
    /// Builds the principal of a user who may still sign in. Use it for work a person set up and that runs later with
    /// their permissions, so it stops once their account is disabled.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <returns>The principal, or <see langword="null"/> when there is no such user, the user is disabled or the Users feature is off.</returns>
    public async Task<ClaimsPrincipal> FindEnabledAsync(string userId)
        => await FindUserAsync(userId) is { } user and not User { IsEnabled: false } ? await _principals.CreateAsync(user) : null;

    /// <summary>
    /// Builds the principal of the site's super user.
    /// </summary>
    /// <returns>The principal, or <see langword="null"/> when the site has none.</returns>
    public async Task<ClaimsPrincipal> FindSuperUserAsync()
        => await FindAsync((await _siteService.GetSiteSettingsAsync()).SuperUser);

    private async Task<IUser> FindUserAsync(string userId)
        => string.IsNullOrEmpty(userId) || _users is null || _principals is null ? null : await _users.FindByIdAsync(userId);
}
