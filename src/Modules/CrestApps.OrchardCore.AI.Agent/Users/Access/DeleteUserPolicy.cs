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
/// Checks the permission to delete users on the user a call names, as the Delete action of the Users page does. It can
/// be granted for the users of one role.
/// </summary>
internal sealed class DeleteUserPolicy : AIToolRecordPolicy<User>
{
    private readonly UserManager<IUser> _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteUserPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="userManager">The user manager.</param>
    public DeleteUserPolicy(
        IAuthorizationService authorizationService,
        UserManager<IUser> userManager)
        : base(authorizationService)
    {
        _userManager = userManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => UsersPermissions.DeleteUsers;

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
        return HasUserId(context, out var userId)
            ? await _userManager.FindByIdAsync(userId.Trim()) as User
            : null;
    }

    /// <summary>
    /// Lets a call that names no user reach the tool, which deletes nothing and answers that the ID is missing. A refusal
    /// here would tell someone who may delete users that they have no access: the check made before a person is asked to
    /// approve a call answers every refusal with the same sentence.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns><see langword="true"/> when the call names no user and the caller may delete users.</returns>
    protected override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        return !HasUserId(context, out _) && await CanOfferAsync(context.User);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return HasUserId(context, out var userId)
            ? $"The current user may not delete a user with the ID '{userId}'. Use listUsers to find the right one."
            : "The current user may not delete users.";
    }

    private static bool HasUserId(AIToolAccessContext context, out string userId)
    {
        return context.Arguments.TryGetFirstString("userId", out userId) && !string.IsNullOrWhiteSpace(userId);
    }
}
