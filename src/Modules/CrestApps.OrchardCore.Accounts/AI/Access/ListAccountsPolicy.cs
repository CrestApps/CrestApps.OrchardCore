using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.AI.Access;

/// <summary>
/// Checks what the list of accounts needs: the permission to list content, and the permission to view the accounts of
/// every account type, since the list holds them all.
/// </summary>
internal sealed class ListAccountsPolicy : AIToolPermissionPolicy
{
    private readonly IAccountContentTypeProvider _accountTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListAccountsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accountTypes">The content types whose items are accounts.</param>
    public ListAccountsPolicy(
        IAuthorizationService authorizationService,
        IAccountContentTypeProvider accountTypes)
        : base(authorizationService)
    {
        _accountTypes = accountTypes;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ListContent;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (!await AuthorizationService.AuthorizeAsync(user, Permission))
        {
            return false;
        }

        foreach (var type in await _accountTypes.GetAccountTypesAsync())
        {
            if (!await AuthorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, new ContentItem { ContentType = type.Name }))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Listing accounts needs the permission to list content and the permission to view the accounts of every account type.");
    }
}
