using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.AI.Agent.Users.Access;

/// <summary>
/// Checks the permission to view users on the user a call names. Everyone may see their own account. The answer holds
/// the user's custom settings, so the permission of each kind of settings the user has is needed too.
/// </summary>
internal sealed class ViewUserPolicy : AIToolRecordPolicy<User>
{
    private readonly UserManager<IUser> _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewUserPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="userManager">The user manager.</param>
    public ViewUserPolicy(
        IAuthorizationService authorizationService,
        UserManager<IUser> userManager)
        : base(authorizationService)
    {
        _userManager = userManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => UsersPermissions.ViewUsers;

    /// <inheritdoc/>
    protected override async ValueTask<User> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        // In the order the tool reads them.
        if (context.Arguments.TryGetFirstString("userId", out var userId))
        {
            return await _userManager.FindByIdAsync(userId.Trim()) as User;
        }

        if (context.Arguments.TryGetFirstString("userName", out var userName))
        {
            return await _userManager.FindByNameAsync(userName.Trim()) as User;
        }

        return context.Arguments.TryGetFirstString("email", out var email)
            ? await _userManager.FindByEmailAsync(email.Trim()) as User
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, User record)
    {
        if (!UserToolAccess.IsCaller(context.User, record) && !await AuthorizationService.AuthorizeAsync(context.User, Permission, record))
        {
            return false;
        }

        // The Custom User Settings feature may be off.
        if (context.Services.GetService<CustomUserSettingsService>() is not { } customUserSettings)
        {
            return true;
        }

        foreach (var type in await customUserSettings.GetAllSettingsTypesAsync())
        {
            if (record.Properties?[type.Name] is JsonObject &&
                !await AuthorizationService.AuthorizeAsync(context.User, OrchardCorePermissions.CreateManageOwnCustomUserSettings(type.Name)))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return "The current user may not see this user, or some of the user's custom settings. Give userId, userName or email. Use listUsers to find the right one.";
    }
}
