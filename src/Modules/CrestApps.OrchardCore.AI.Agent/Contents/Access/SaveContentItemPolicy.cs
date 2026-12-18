using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks what saving a content item needs, as its editor does: the permission to edit, and the one to publish unless the
/// item is saved as a draft. An existing item is checked on its latest version. A new one is checked as the Create page
/// checks it: on an item of that content type owned by the caller, which has no content item ID yet.
/// </summary>
internal sealed class SaveContentItemPolicy : ContentItemToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SaveContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public SaveContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (!ContentItemArgument.TryRead(context.Arguments, out var payload))
        {
            return null;
        }

        var contentItemId = ContentItemArgument.GetString(payload, nameof(ContentItem.ContentItemId));

        if (!string.IsNullOrWhiteSpace(contentItemId) && await ContentManager.GetAsync(contentItemId, VersionOptions.Latest) is { } contentItem)
        {
            return contentItem;
        }

        var contentType = ContentItemArgument.GetString(payload, nameof(ContentItem.ContentType));
        var definition = string.IsNullOrEmpty(contentType)
            ? null
            : await ContentDefinitionManager.GetTypeDefinitionAsync(contentType);

        return definition is null
            ? null
            : new ContentItem
            {
                ContentType = definition.Name,
                Owner = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            };
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) &&
            (context.Arguments.GetFirstValueOrDefault("isDraft", false) || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return "The contentItem argument must be a JSON object that names an existing content item the user may edit, or a content type they may create items of. Publishing it needs the permission to publish too. Use listContentTypesDefinitions to find the content types; a new content type is created before its first item.";
    }
}
