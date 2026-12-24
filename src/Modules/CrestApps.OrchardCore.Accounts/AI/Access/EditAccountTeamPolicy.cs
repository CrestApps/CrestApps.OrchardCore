using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.AI.Access;

/// <summary>
/// Checks what choosing an account's owner and team needs: the permission to choose them, which the team editor asks
/// for too, and everything changing the account needs.
/// </summary>
internal sealed class EditAccountTeamPolicy : EditAccountPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EditAccountTeamPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="accountTypes">The content types whose items are accounts.</param>
    public EditAccountTeamPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IAccountContentTypeProvider accountTypes)
        : base(authorizationService, contentManager, accountTypes)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => AccountsPermissions.ManageAccountTeams;

    /// <summary>
    /// Determines whether a user may pick the tool: they may choose the owner and team of accounts, and edit accounts of
    /// at least one type or their own.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) && await base.CanOfferAsync(user);
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, Permission) && await base.IsAuthorizedAsync(context, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return $"{base.GetRefusal(context)} Choosing the owner and team of an account also needs the permission to choose them.";
    }
}
