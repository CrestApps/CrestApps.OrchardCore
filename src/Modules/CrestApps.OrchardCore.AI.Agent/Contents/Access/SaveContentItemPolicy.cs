using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks what saving a content item needs, as its editor does: the permission to edit, and the one to publish unless the
/// item is saved as a draft. An existing item is checked on its latest version. A new one is checked as the Create page
/// checks it: on an item of that content type owned by the caller, which has no content item ID yet. The items nested in
/// the payload, and the stored ones it removes, are checked too.
/// </summary>
internal sealed class SaveContentItemPolicy : NestedContentItemsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SaveContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="schemaDefinitions">The schemas of the content parts and fields.</param>
    public SaveContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IEnumerable<IContentSchemaDefinition> schemaDefinitions)
        : base(authorizationService, contentManager, contentDefinitionManager, schemaDefinitions)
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

        return await CreateNewItemAsync(context, ContentItemArgument.GetString(payload, nameof(ContentItem.ContentType)));
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) &&
            (context.Arguments.GetFirstValueOrDefault("isDraft", false) || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record)) &&
            ContentItemArgument.TryRead(context.Arguments, out var payload) &&
            await MayUseListAsync(context) &&
            await MaySaveNestedItemsAsync(context, record, NestedContentItemTree.ToJson(context.Services, record), payload);
    }

    // As in the editor, an item goes in a list without a permission for the item that has the list. The caller must see that
    // item, though: the tool says what it is.
    private async Task<bool> MayUseListAsync(AIToolAccessContext context)
    {
        if (!context.Arguments.TryGetFirstString("listContentItemId", out var listContentItemId) || string.IsNullOrWhiteSpace(listContentItemId))
        {
            return true;
        }

        var list = await ContentManager.GetAsync(listContentItemId.Trim(), VersionOptions.Latest);

        return list is null || await AuthorizationService.AuthorizeAsync(context.User, list.Published ? CommonPermissions.ViewContent : CommonPermissions.PreviewContent, list);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return "The contentItem argument must be a JSON object that names an existing content item the user may edit, or a content type they may create items of. Publishing it needs the permission to publish too, and listContentItemId must be an item the user may view. The user must also be allowed to edit each content item nested in it, or to create it when it is new, and to delete each stored nested item that a list in it leaves out: an item missing from a list that is sent, or sent without its ContentItemId, is removed. To keep nested items as they are, leave out the whole part of the top content item that holds them. saveNestedContentItem, when available, changes one nested item without the others. Use listContentTypesDefinitions to find the content types; a new content type is created before its first item.";
    }
}
