using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.AI.Agent.Users.Access;

/// <summary>
/// Checks the permission to edit users on the user a call names, as the Edit action of the Users page does. It can be
/// granted for the users of one role, and for the caller's own account.
/// </summary>
internal sealed class EditUserPolicy : AIToolRecordPolicy<User>
{
    private readonly UserManager<IUser> _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditUserPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="userManager">The user manager.</param>
    public EditUserPolicy(
        IAuthorizationService authorizationService,
        UserManager<IUser> userManager)
        : base(authorizationService)
    {
        _userManager = userManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => UsersPermissions.EditUsers;

    /// <summary>
    /// Determines whether a user may pick the tool. The permission is also granted for the users of one role, so it is asked
    /// for on a user without roles, as the Users page does.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, Permission, new User());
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
        return await AuthorizationService.AuthorizeAsync(context.User, Permission, record) &&
            (!UserToolAccess.IsCaller(context.User, record) || await AuthorizationService.AuthorizeAsync(context.User, UsersPermissions.EditOwnUser));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("userId", out var userId)
            ? $"The current user may not edit a user with the ID '{userId}'. Use listUsers to find the right one."
            : "The userId argument is required.";
    }
}
