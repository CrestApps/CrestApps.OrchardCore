using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks what the owner editor of a content item needs: the permission to edit the item, to edit its owner, and to publish
/// it when it has a published version, because that version gets the new owner too.
/// </summary>
internal sealed class ChangeContentItemOwnerPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeContentItemOwnerPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ChangeContentItemOwnerPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContentOwner;

    /// <summary>
    /// Determines whether a user may pick the tool. The owner permission is not granted for one content type or for own
    /// content, so it is asked for on its own.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, Permission);
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        // The owner editor is on the edit page, which checks EditContent on the item before any editor runs. Without that
        // check a caller who holds EditContentOwner and the "own content" permissions could take someone else's item.
        if (!await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) ||
            !await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContentOwner, record))
        {
            return false;
        }

        // Changing the published version changes the live item, which needs PublishContent as publishing an edit does.
        var published = record.Published
            ? record
            : await ContentManager.GetAsync(record.ContentItemId, VersionOptions.Published);

        return published is null || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, published);
    }
}
