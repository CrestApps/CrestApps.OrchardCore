using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Flows;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks what changing an item nested in a content item needs on that content item: the permission to edit, and the one to
/// publish unless the change is saved as a draft. When the content type of the nested item is securable, the
/// permission on the nested item is needed too, as in the content item's editor: to edit it, or to remove it. The content
/// item is checked with the content the call brings in as well, so Liquid in it needs the permission to manage Liquid
/// templates.
/// </summary>
internal sealed class EditNestedContentItemPolicy : ContentItemToolPolicy
{
    // The tool replaces the lists of a nested item too.
    private static readonly JsonMergeSettings _replaceArrays = new()
    {
        MergeArrayHandling = MergeArrayHandling.Replace,
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="EditNestedContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public EditNestedContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) &&
            (context.Arguments.GetFirstValueOrDefault("isDraft", true) || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record)) &&
            await MayChangeTheNestedItemAsync(context, record) &&
            await MayHoldTheChangeAsync(context, record);
    }

    // The content of the call, with the items nested in it at any depth.
    private async Task<bool> MayHoldTheChangeAsync(AIToolAccessContext context, ContentItem record)
    {
        if (context.ToolName != SaveNestedContentItemTool.TheName ||
            !AgentToolArguments.TryReadJsonObject(context.Arguments, "contentItem", out var payload) ||
            payload is null)
        {
            return true;
        }

        if (!await ContentItemEditAuthorization.MayHoldAsync(context.Services, context.User, record, payload, context.Arguments.GetFirstValueOrDefault("isDraft", true)))
        {
            return false;
        }

        JsonObject before = null;
        var after = payload;

        if (context.Arguments.TryGetFirstString("nestedContentItemId", out var nestedContentItemId))
        {
            var root = NestedContentItemTree.ToJson(context.Services, record);

            before = NestedContentItemTree.Find(await NestedContentItemTree.GetEntriesAsync(ContentDefinitionManager, root), nestedContentItemId)?.Item;

            // The tool says that there is no such nested item, and changes nothing.
            if (before is null)
            {
                return true;
            }

            after = before.DeepClone().AsObject();
            after.Merge(payload, _replaceArrays);
        }

        return await ContentItemEditAuthorization.MayChangeNestedItemsAsync(context.Services, context.User, before, after);
    }

    // The nested item the call names, or the new one it adds, as the tools find it.
    private async Task<bool> MayChangeTheNestedItemAsync(AIToolAccessContext context, ContentItem record)
    {
        var permission = context.ToolName == RemoveNestedContentItemTool.TheName
            ? CommonPermissions.DeleteContent
            : CommonPermissions.EditContent;

        ContentItem nestedItem;

        if (context.Arguments.TryGetFirstString("nestedContentItemId", out var nestedContentItemId))
        {
            var root = NestedContentItemTree.ToJson(context.Services, record);
            var entry = NestedContentItemTree.Find(await NestedContentItemTree.GetEntriesAsync(ContentDefinitionManager, root), nestedContentItemId);

            // The tool says that there is no such nested item, and changes nothing.
            if (entry is null)
            {
                return true;
            }

            nestedItem = NestedContentItemTree.ToContentItem(context.Services, entry.Item);
        }
        else if (context.ToolName == SaveNestedContentItemTool.TheName &&
            AgentToolArguments.TryReadJsonObject(context.Arguments, "contentItem", out var payload) &&
            payload?.FirstOrDefault(property => string.Equals(property.Key, nameof(ContentItem.ContentType), StringComparison.OrdinalIgnoreCase)) is { Key: { } key } &&
            NestedContentItemTree.GetString(payload, key) is { } contentType &&
            !string.IsNullOrWhiteSpace(contentType))
        {
            // A new nested item belongs to the caller, as a new content item does.
            nestedItem = new ContentItem
            {
                ContentType = contentType.Trim(),
                Owner = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            };
        }
        else
        {
            return true;
        }

        var definition = await ContentDefinitionManager.GetTypeDefinitionAsync(nestedItem.ContentType);

        return definition is null || !definition.IsSecurable() || await AuthorizationService.AuthorizeAsync(context.User, permission, nestedItem);
    }
}
