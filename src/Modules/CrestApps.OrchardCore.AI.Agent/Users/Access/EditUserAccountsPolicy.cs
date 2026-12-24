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
/// Checks the permission to edit users on every user a call names, as the bulk actions of the Users page do. One user
/// the caller may not edit refuses the whole call, so nothing is changed halfway.
/// </summary>
internal sealed class EditUserAccountsPolicy : AIToolPermissionPolicy
{
    private readonly UserManager<IUser> _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditUserAccountsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="userManager">The user manager.</param>
    public EditUserAccountsPolicy(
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
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A person who may only edit their own account must not confirm their own e-mail address or unlock themselves.
        if (!await CanOfferAsync(context.User))
        {
            return AIToolAccessDecision.Refuse();
        }

        var userIds = context.Arguments.TryGetFirst<string[]>("userIds", out var given) && given is not null
            ? UserToolAccess.CleanIds(given)
            : [];

        // The tool refuses more users than it takes in one call, and changes nothing.
        if (userIds.Count > UserToolAccess.MaxUsers)
        {
            return AIToolAccessDecision.Allow();
        }

        foreach (var userId in userIds)
        {
            if (await _userManager.FindByIdAsync(userId) is not User user || !await AuthorizationService.AuthorizeAsync(context.User, Permission, user))
            {
                return AIToolAccessDecision.Refuse($"Nothing was changed: the current user may not edit a user with the ID '{userId}'. Use listUsers to find the right users.");
            }
        }

        return AIToolAccessDecision.Allow();
    }
}
