using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.B2B.AI.Access;

/// <summary>
/// Checks what the Business buying card of an account's editor needs: the permission to manage B2B accounts, the one to
/// edit the account, and the one to publish it when the change is published.
/// </summary>
internal sealed class EditB2BAccountPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;
    private readonly IAccountContentTypeProvider _accountTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditB2BAccountPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="accountTypes">The content types whose items are accounts.</param>
    public EditB2BAccountPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IAccountContentTypeProvider accountTypes)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _accountTypes = accountTypes;
    }

    /// <inheritdoc/>
    public override Permission Permission => B2BAccountsPermissions.ManageB2BAccounts;

    /// <summary>
    /// Determines whether a user may pick the tool: they may manage B2B accounts, and edit accounts of at least one type or
    /// their own.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) &&
            await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, CommonPermissions.EditContent, await _accountTypes.GetAccountTypesAsync(), _contentManager);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (B2BAccountsAIToolBase.ReadString(context.Arguments, "contentItemId") is not { } contentItemId ||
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
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission) ||
            !await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record))
        {
            return false;
        }

        if (IsSavingADraft(context))
        {
            return true;
        }

        // The tool publishes the change of an account that has a published version, and keeps any other in its draft.
        var hasPublishedVersion = record.Published ||
            await _contentManager.GetAsync(record.ContentItemId, VersionOptions.Published) is not null;

        return !hasPublishedVersion || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        if (B2BAccountsAIToolBase.ReadString(context.Arguments, "contentItemId") is not { } contentItemId)
        {
            return "The contentItemId argument is required. Use listAccounts to find it.";
        }

        return IsSavingADraft(context)
            ? $"The current user may not change the business buying of an account with the ID '{contentItemId}'. It needs the permission to manage B2B accounts and the one to edit the account. Use listAccounts to find the right one."
            : $"The current user may not change the business buying of an account with the ID '{contentItemId}' and publish it. It needs the permission to manage B2B accounts and the ones to edit and publish the account. Pass saveAsDraft: true to save the change in a draft, or use listAccounts to find the right account.";
    }

    private static bool IsSavingADraft(AIToolAccessContext context)
    {
        return B2BAccountsAIToolBase.ReadBool(context.Arguments, "saveAsDraft") == true;
    }
}
