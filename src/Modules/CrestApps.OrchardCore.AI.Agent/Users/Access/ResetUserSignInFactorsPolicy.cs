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
/// Checks the permission to turn off two-factor authentication for users. Resetting the key of an authenticator app
/// also needs the permission to edit that user.
/// </summary>
internal sealed class ResetUserSignInFactorsPolicy : AIToolPermissionPolicy
{
    private readonly UserManager<IUser> _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResetUserSignInFactorsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="userManager">The user manager.</param>
    public ResetUserSignInFactorsPolicy(
        IAuthorizationService authorizationService,
        UserManager<IUser> userManager)
        : base(authorizationService)
    {
        _userManager = userManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => UsersPermissions.DisableTwoFactorAuthenticationForUsers;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        if (!AgentToolArguments.TryReadStrings(context.Arguments, "factors", out var factors) ||
            factors?.Any(factor => string.Equals(factor?.Trim(), ResetUserSignInFactorsTool.AuthenticatorAppFactor, StringComparison.OrdinalIgnoreCase)) != true)
        {
            return AIToolAccessDecision.Allow();
        }

        var user = context.Arguments.TryGetFirstString("userId", out var userId)
            ? await _userManager.FindByIdAsync(userId.Trim()) as User
            : null;

        return user is not null && await AuthorizationService.AuthorizeAsync(context.User, UsersPermissions.EditUsers, user)
            ? AIToolAccessDecision.Allow(user)
            : AIToolAccessDecision.Refuse("Resetting the authenticator app needs a user the current user may edit. Use listUsers to find the right one.");
    }
}
