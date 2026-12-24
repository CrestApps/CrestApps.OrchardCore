using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.AI.Access;

/// <summary>
/// Checks what changing an account needs, as its editor does: the permission to edit the account, and the one to publish
/// it when the change is published. Both can be granted for one content type or for the caller's own accounts.
/// </summary>
internal class EditAccountPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;
    private readonly IAccountContentTypeProvider _accountTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditAccountPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="accountTypes">The content types whose items are accounts.</param>
    public EditAccountPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IAccountContentTypeProvider accountTypes)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _accountTypes = accountTypes;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <summary>
    /// Determines whether a user may pick the tool: they may edit accounts of at least one type, or their own.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, CommonPermissions.EditContent, await _accountTypes.GetAccountTypesAsync(), _contentManager);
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
        if (!await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record))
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
        if (AccountsAIToolBase.ReadString(context.Arguments, "contentItemId") is not { } contentItemId)
        {
            return "The contentItemId argument is required. Use listAccounts to find it.";
        }

        return IsSavingADraft(context)
            ? $"The current user may not change an account with the ID '{contentItemId}'. Use listAccounts to find the right one."
            : $"The current user may not change and publish an account with the ID '{contentItemId}'. Pass saveAsDraft: true to save the change in a draft, or use listAccounts to find the right account.";
    }

    private static bool IsSavingADraft(AIToolAccessContext context)
    {
        return AccountsAIToolBase.ReadBool(context.Arguments, "saveAsDraft") == true;
    }
}
