using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentLocalization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ContentLocalization.Access;

/// <summary>
/// Checks what the Localize action of a content item checks: the permission to localize the item, and to edit items of its
/// content type.
/// </summary>
internal sealed class LocalizeContentItemPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LocalizeContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public LocalizeContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContentLocalizationPermissions.LocalizeContent;

    /// <summary>
    /// Determines whether a user may pick the tool. Localizing only their own content is enough.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, ContentLocalizationPermissions.LocalizeOwnContent);
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, Permission, record) &&
            await AuthorizationService.AuthorizeContentTypeAsync(context.User, CommonPermissions.EditContent, record.ContentType, context.User.FindFirstValue(ClaimTypes.NameIdentifier));
    }
}
