using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Finds the people a permission is granted to, such as the staff told about something that needs them.
/// </summary>
public static class PermissionHolders
{
    /// <summary>
    /// Lists the users of the Administrator role and of every role granted the permission, or a permission that implies
    /// it, each once.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, for the roles and the users.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="maxUsers">The most users listed.</param>
    /// <returns>The users, or none when the site has no users or roles feature.</returns>
    public static async Task<IReadOnlyList<IUser>> ListUsersAsync(IServiceProvider serviceProvider, Permission permission, int maxUsers = 100)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);

        return await ListUsersAsync(serviceProvider.GetService<UserManager<IUser>>(), serviceProvider.GetService<IRoleService>(), permission, maxUsers);
    }

    /// <summary>
    /// Lists the users of the Administrator role and of every role granted the permission, or a permission that implies
    /// it, each once.
    /// </summary>
    /// <param name="userManager">The users, or <see langword="null"/> when the site has no users feature.</param>
    /// <param name="roleService">The roles, or <see langword="null"/> when the site has no roles feature.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="maxUsers">The most users listed.</param>
    /// <returns>The users, or none when the site has no users or roles feature.</returns>
    public static async Task<IReadOnlyList<IUser>> ListUsersAsync(UserManager<IUser> userManager, IRoleService roleService, Permission permission, int maxUsers = 100)
    {
        ArgumentNullException.ThrowIfNull(permission);

        if (userManager is null)
        {
            return [];
        }

        var names = new HashSet<string>(StringComparer.Ordinal) { permission.Name };

        foreach (var implying in permission.ImpliedBy ?? [])
        {
            names.Add(implying.Name);
        }

        // Administrators first, so they're listed when there are more users than the most listed.
        var roles = new List<string> { OrchardCoreConstants.Roles.Administrator };

        if (roleService is not null)
        {
            foreach (var role in await roleService.GetRolesAsync())
            {
                if (role is Role editable &&
                    !roles.Contains(role.RoleName, StringComparer.OrdinalIgnoreCase) &&
                    editable.RoleClaims?.Any(claim => claim.ClaimType == Permission.ClaimType && names.Contains(claim.ClaimValue)) == true)
                {
                    roles.Add(role.RoleName);
                }
            }
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var users = new List<IUser>();

        foreach (var role in roles)
        {
            foreach (var user in await userManager.GetUsersInRoleAsync(role))
            {
                if (users.Count >= maxUsers)
                {
                    return users;
                }

                // A disabled user can't sign in, so nothing is theirs to do.
                if (user is not User { IsEnabled: false } && await userManager.GetUserIdAsync(user) is { Length: > 0 } id && ids.Add(id))
                {
                    users.Add(user);
                }
            }
        }

        return users;
    }
}
