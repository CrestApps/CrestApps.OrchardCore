using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.AI.Access;

/// <summary>
/// Checks what opening an account's page in the admin needs: the admin panel, the list of content items, and the
/// permission to view that account, on its latest version. Every signed-in user may view content by default, so that
/// permission alone would show customers each other's accounts.
/// </summary>
internal sealed class ViewAccountPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;
    private readonly IAccountContentTypeProvider _accountTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewAccountPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="accountTypes">The content types whose items are accounts.</param>
    public ViewAccountPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IAccountContentTypeProvider accountTypes)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _accountTypes = accountTypes;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ViewContent;

    /// <summary>
    /// Determines whether a user may pick the tool: they may open the admin panel and list content items.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, AdminPermissions.AccessAdminPanel) &&
            await AuthorizationService.AuthorizeAsync(user, CommonPermissions.ListContent);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (AccountsAIToolBase.ReadString(context.Arguments, "contentItemId") is not { } contentItemId ||
            await _contentManager.GetAsync(contentItemId, VersionOptions.Latest) is not { } account)
        {
            return null;
        }

        return await _accountTypes.IsAccountTypeAsync(account.ContentType)
            ? account
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await CanOfferAsync(context.User) && await AuthorizationService.AuthorizeAsync(context.User, Permission, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return AccountsAIToolBase.ReadString(context.Arguments, "contentItemId") is { } contentItemId
            ? $"The current user may not see an account with the ID '{contentItemId}'. Use listAccounts to find the right one."
            : "The contentItemId argument is required. Use listAccounts to find it.";
    }
}
