using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Roles;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.AI.Agent.Users.Access;

/// <summary>
/// Checks what explaining the access of a user needs: the permission to view roles, the one to view that user (everyone
/// may ask about their own account), and the one to view the content item when the call names one.
/// </summary>
internal sealed class ExplainUserAccessPolicy : AIToolRecordPolicy<User>
{
    private readonly UserManager<IUser> _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExplainUserAccessPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="userManager">The user manager.</param>
    public ExplainUserAccessPolicy(
        IAuthorizationService authorizationService,
        UserManager<IUser> userManager)
        : base(authorizationService)
    {
        _userManager = userManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => RolesPermissions.ViewRoles;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) && await AuthorizationService.AuthorizeAsync(user, UsersPermissions.ViewUsers);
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
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission) ||
            (!UserToolAccess.IsCaller(context.User, record) && !await AuthorizationService.AuthorizeAsync(context.User, UsersPermissions.ViewUsers, record)))
        {
            return false;
        }

        // The Contents feature may be off.
        if (!context.Arguments.TryGetFirstString("contentItemId", out var contentItemId) || context.Services.GetService<IContentManager>() is not { } contentManager)
        {
            return true;
        }

        return await contentManager.GetAsync(contentItemId.Trim(), VersionOptions.Latest) is { } contentItem &&
            await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.ViewContent, contentItem);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("userId", out _)
            ? "The current user may not see this user, the roles of the site or the content item of the question. Use listUsers and listContentItems to find the right ones."
            : "The userId argument is required.";
    }
}
