using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.B2B.AI.Access;

/// <summary>
/// Checks what the B2B summary of an account needs: the permission to manage B2B accounts, and the permission to view
/// that account, on its latest version as the tool reads it.
/// </summary>
internal sealed class ViewB2BAccountPolicy : AIToolRecordPolicy<ContentItem>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewB2BAccountPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ViewB2BAccountPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => B2BAccountsPermissions.ManageB2BAccounts;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var (account, _) = await B2BAccountsAIToolBase.LoadAccountAsync(context.Services, B2BAccountsAIToolBase.ReadString(context.Arguments, "contentItemId"));

        return account;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, Permission) &&
            await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.ViewContent, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return B2BAccountsAIToolBase.ReadString(context.Arguments, "contentItemId") is { } contentItemId
            ? $"The current user may not see a B2B account with the ID '{contentItemId}'. Use listAccounts to find the right one."
            : "The contentItemId argument is required. Use listAccounts to find it.";
    }
}
