using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.AI.Agent.Users.Access;

/// <summary>
/// Checks what changing the roles of a user needs: the permission to edit that user, and the one to assign each role
/// the call adds or removes. Both can be granted for one role.
/// </summary>
internal sealed class SetUserRolesPolicy : AIToolRecordPolicy<User>
{
    private readonly UserManager<IUser> _userManager;
    private readonly IRoleService _roleService;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetUserRolesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="roleService">The role service.</param>
    public SetUserRolesPolicy(
        IAuthorizationService authorizationService,
        UserManager<IUser> userManager,
        IRoleService roleService)
        : base(authorizationService)
    {
        _userManager = userManager;
        _roleService = roleService;
    }

    /// <inheritdoc/>
    public override Permission Permission => UsersPermissions.AssignRoleToUsers;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (!await AuthorizationService.AuthorizeAsync(user, UsersPermissions.EditUsers, new User()))
        {
            return false;
        }

        foreach (var role in await _roleService.GetAssignableRolesAsync())
        {
            if (await AuthorizationService.AuthorizeAsync(user, Permission, role))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    protected override async ValueTask<User> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("userId", out var userId)
            ? await _userManager.FindByIdAsync(userId.Trim()) as User
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, User record)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, UsersPermissions.EditUsers, record))
        {
            return false;
        }

        var names = GetNames(context, "add").Concat(GetNames(context, "remove")).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // The tool refuses a role that does not exist.
        foreach (var role in (await _roleService.GetAssignableRolesAsync()).Where(role => names.Contains(role.RoleName)))
        {
            if (!await AuthorizationService.AuthorizeAsync(context.User, Permission, role))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("userId", out var userId)
            ? $"The current user may not change these roles of a user with the ID '{userId}'. It needs the permission to edit that user and to assign each of the roles. Use listUsers to find the right user."
            : "The userId argument is required.";
    }

    private static IEnumerable<string> GetNames(AIToolAccessContext context, string argument)
    {
        return context.Arguments.TryGetFirst<string[]>(argument, out var names) && names is not null
            ? names.Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim())
            : [];
    }
}
