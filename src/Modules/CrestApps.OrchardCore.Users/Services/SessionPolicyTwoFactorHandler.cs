using System.Security.Claims;
using CrestApps.OrchardCore.Users.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Events;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Requires two-factor sign-in of the people the session policy names: the members of its roles, and the holders of
/// its permissions, through their roles (an administrator holds them all). Orchard Core's two-factor feature then sends
/// a person without a second factor to set one up before going on.
/// </summary>
/// <remarks>
/// The permissions are checked on a principal made from the person's roles and their claims, not with the site's
/// claims principal factory, which asks this handler and would call it again.
/// </remarks>
internal sealed class SessionPolicyTwoFactorHandler : ITwoFactorAuthenticationHandler
{
    private const string AuthenticationType = "SessionPolicy";

    private readonly UserManager<IUser> _userManager;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IPermissionProvider> _permissionProviders;
    private readonly IServiceProvider _serviceProvider;

    public SessionPolicyTwoFactorHandler(
        UserManager<IUser> userManager,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        IEnumerable<IPermissionProvider> permissionProviders,
        IServiceProvider serviceProvider)
    {
        _userManager = userManager;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _permissionProviders = permissionProviders;
        _serviceProvider = serviceProvider;
    }

    public async Task<bool> IsRequiredAsync(IUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var settings = await _siteService.GetSettingsAsync<SessionPolicySettings>();
        var roleNames = settings.TwoFactorRoles?.Where(role => !string.IsNullOrWhiteSpace(role)).ToList() ?? [];
        var permissionNames = settings.TwoFactorPermissions?.Where(permission => !string.IsNullOrWhiteSpace(permission)).ToHashSet(StringComparer.Ordinal) ?? [];

        if ((roleNames.Count == 0 && permissionNames.Count == 0) || !_userManager.SupportsUserRole)
        {
            return false;
        }

        var userRoles = await _userManager.GetRolesAsync(user);

        if (roleNames.Any(role => userRoles.Contains(role, StringComparer.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (permissionNames.Count == 0)
        {
            return false;
        }

        var principal = await CreatePrincipalAsync(user, userRoles);

        foreach (var permission in await FindPermissionsAsync(permissionNames))
        {
            if (await _authorizationService.AuthorizeAsync(principal, permission))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<ClaimsPrincipal> CreatePrincipalAsync(IUser user, IList<string> roleNames)
    {
        var identity = new ClaimsIdentity(AuthenticationType, ClaimTypes.Name, ClaimTypes.Role);

        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, await _userManager.GetUserIdAsync(user)));
        identity.AddClaim(new Claim(ClaimTypes.Name, await _userManager.GetUserNameAsync(user)));

        var roleManager = _serviceProvider.GetService<RoleManager<IRole>>();

        foreach (var roleName in roleNames)
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, roleName));

            if (roleManager is { SupportsRoleClaims: true } && await roleManager.FindByNameAsync(roleName) is { } role)
            {
                identity.AddClaims(await roleManager.GetClaimsAsync(role));
            }
        }

        return new ClaimsPrincipal(identity);
    }

    private async Task<IReadOnlyList<Permission>> FindPermissionsAsync(HashSet<string> names)
    {
        var found = new Dictionary<string, Permission>(StringComparer.Ordinal);

        foreach (var provider in _permissionProviders)
        {
            foreach (var permission in await provider.GetPermissionsAsync())
            {
                if (names.Contains(permission.Name))
                {
                    found.TryAdd(permission.Name, permission);
                }
            }
        }

        // A permission of a feature that is off is held by no one, as the site would answer.
        return [.. found.Values];
    }
}
