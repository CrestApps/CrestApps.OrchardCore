using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.AI.Access;

/// <summary>
/// Checks the permission to edit users on the user a call names, as the user editor does. It can be granted for the users
/// of one role, and another module can refuse it for an account that is managed somewhere else. Changing an avatar also
/// needs the permission to manage media, as the avatar card of the editor does.
/// </summary>
internal sealed class EditUserProfilePolicy : AIToolRecordPolicy<User>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EditUserProfilePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public EditUserProfilePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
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
        return await UsersAIToolBase.FindUserAsync(context.Services, ReadUserId(context));
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, User record)
    {
        return await base.IsAuthorizedAsync(context, record) &&
            (context.ToolName != SetUserAvatarTool.TheName || await AuthorizationService.AuthorizeAsync(context.User, MediaPermissions.ManageMedia));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        if (ReadUserId(context) is not { } userId)
        {
            return "The userId argument is required. Use searchForUsers to find it.";
        }

        return context.ToolName == SetUserAvatarTool.TheName
            ? $"The current user may not change the avatar of a user with the ID '{userId}'. It needs the permission to manage media and the one to edit that user. Use searchForUsers to find the right one."
            : $"The current user may not edit a user with the ID '{userId}'. Use searchForUsers to find the right one.";
    }

    private static string ReadUserId(AIToolAccessContext context)
    {
        return UsersAIToolBase.ReadString(context.Arguments, "userId");
    }
}
