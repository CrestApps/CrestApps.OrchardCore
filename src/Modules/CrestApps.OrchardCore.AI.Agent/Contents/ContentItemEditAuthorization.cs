using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Flows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Decides whether the caller may save a content item as it will be after a change. The rule of a tool runs before the
/// payload is merged, so it sees only the item that is stored, or an empty new one. What the payload brings in counts too:
/// Orchard Core asks for the permission to manage Liquid templates when an item, or one nested in it at any depth, holds
/// Liquid, and its Flow and Bag editors ask for the permission on each nested item of a securable content type.
/// </summary>
internal static class ContentItemEditAuthorization
{
    /// <summary>
    /// What a tool answers when the caller may not save the item as it would be after the change.
    /// </summary>
    public const string Refusal = "Nothing was saved: the user does not have the permission to save this content item with that content. The content type of an item nested in it, or Liquid in it, can need a permission of its own.";

    // The name the content types of the nested items get in the copy that is only authorized and never saved.
    private const string NestedContentTypesName = "NestedContentTypes";

    /// <summary>
    /// Determines whether the caller of the tool may save the content item.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="contentItem">The content item with the change, which this method leaves as it is.</param>
    /// <param name="stored">The stored content item without the change, or <see langword="null"/> for a new one.</param>
    /// <param name="isDraft">Whether the item is saved as a draft; publishing it needs a permission of its own.</param>
    /// <returns><see langword="true"/> when the caller may save it.</returns>
    public static async Task<bool> MaySaveAsync(IServiceProvider services, ContentItem contentItem, ContentItem stored, bool isDraft)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(contentItem);

        var user = AIToolCallerPrincipal.Get(services) ?? new ClaimsPrincipal(new ClaimsIdentity());
        var content = (JsonObject)contentItem.Content;
        var authorized = CopyWithNestedContentTypes(contentItem, content);

        if (stored is null)
        {
            // A new item is checked as the Create page checks it: as an item of the caller.
            authorized.Owner = user.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        return await MayEditAsync(services, user, authorized, isDraft) &&
            await MayChangeNestedItemsAsync(services, user, stored is null ? null : (JsonObject)stored.Content, content);
    }

    /// <summary>
    /// Determines whether the user may edit the content item once it also holds the added content.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="user">The user.</param>
    /// <param name="contentItem">The stored content item, which this method leaves as it is.</param>
    /// <param name="added">The JSON of the content item that is added or changed in it.</param>
    /// <param name="isDraft">Whether the item is saved as a draft; publishing it needs a permission of its own.</param>
    /// <returns><see langword="true"/> when the user may edit it.</returns>
    public static Task<bool> MayHoldAsync(IServiceProvider services, ClaimsPrincipal user, ContentItem contentItem, JsonObject added, bool isDraft)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(contentItem);
        ArgumentNullException.ThrowIfNull(added);

        return MayEditAsync(services, user, CopyWithNestedContentTypes(contentItem, added), isDraft);
    }

    /// <summary>
    /// Determines whether the user may make the changes to the items nested in some content, as the editors of the Flow and
    /// Bag parts do: a nested item of a securable content type needs the permission to edit it when it is new or changed,
    /// and to delete it when it is gone.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="user">The user.</param>
    /// <param name="before">The content before the change, or <see langword="null"/> when there was none.</param>
    /// <param name="after">The content after the change.</param>
    /// <returns><see langword="true"/> when the user may make them.</returns>
    public static async Task<bool> MayChangeNestedItemsAsync(IServiceProvider services, ClaimsPrincipal user, JsonObject before, JsonObject after)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(after);

        var storedItems = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in GetNestedItems(before))
        {
            if (GetString(item, nameof(ContentItem.ContentItemId)) is { Length: > 0 } id)
            {
                storedItems.TryAdd(id, item);
            }
        }

        foreach (var item in GetNestedItems(after))
        {
            var contentType = GetString(item, nameof(ContentItem.ContentType));

            if (storedItems.Remove(GetString(item, nameof(ContentItem.ContentItemId)) ?? string.Empty, out var storedItem))
            {
                if (JsonNode.DeepEquals(storedItem, item))
                {
                    continue;
                }

                if (!await IsNestedItemAllowedAsync(services, user, CommonPermissions.EditContent, NestedContentItemTree.ToContentItem(services, storedItem)))
                {
                    return false;
                }

                if (string.Equals(GetString(storedItem, nameof(ContentItem.ContentType)), contentType, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            // A new nested item belongs to the caller, as a new content item does.
            var newItem = new ContentItem
            {
                ContentType = contentType,
                Owner = user.FindFirstValue(ClaimTypes.NameIdentifier),
            };

            if (!await IsNestedItemAllowedAsync(services, user, CommonPermissions.EditContent, newItem))
            {
                return false;
            }
        }

        foreach (var removed in storedItems.Values)
        {
            if (!await IsNestedItemAllowedAsync(services, user, CommonPermissions.DeleteContent, NestedContentItemTree.ToContentItem(services, removed)))
            {
                return false;
            }
        }

        return true;
    }

    private static async Task<bool> MayEditAsync(IServiceProvider services, ClaimsPrincipal user, ContentItem contentItem, bool isDraft)
    {
        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        return await authorizationService.AuthorizeAsync(user, CommonPermissions.EditContent, contentItem) &&
            (isDraft || await authorizationService.AuthorizeAsync(user, CommonPermissions.PublishContent, contentItem));
    }

    private static async Task<bool> IsNestedItemAllowedAsync(IServiceProvider services, ClaimsPrincipal user, Permission permission, ContentItem nestedItem)
    {
        var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(nestedItem.ContentType);

        return definition is null ||
            !definition.IsSecurable() ||
            await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, permission, nestedItem);
    }

    // Orchard Core finds nested items by a property named exactly ContentType, and a model may write it in another case. So
    // the copy also lists each nested content type under that exact name, all of them when an item names several.
    private static ContentItem CopyWithNestedContentTypes(ContentItem contentItem, JsonObject content)
    {
        var copy = contentItem.Clone();
        var types = new JsonArray();

        foreach (var contentType in GetNestedItems(content)
            .Append(content)
            .SelectMany(item => GetStrings(item, nameof(ContentItem.ContentType)))
            .Where(contentType => !string.IsNullOrEmpty(contentType))
            .Distinct(StringComparer.Ordinal))
        {
            types.Add((JsonNode)new JsonObject
            {
                [nameof(ContentItem.ContentType)] = contentType,
            });
        }

        if (types.Count > 0)
        {
            ((JsonObject)copy.Content)[NestedContentTypesName] = types;
        }

        return copy;
    }

    // The objects with a content type at any depth, without the given object itself.
    internal static IEnumerable<JsonObject> GetNestedItems(JsonObject content)
    {
        var pending = new Stack<JsonNode>(content?.Select(property => property.Value) ?? []);

        while (pending.TryPop(out var node))
        {
            if (node is JsonArray array)
            {
                foreach (var item in array)
                {
                    pending.Push(item);
                }
            }
            else if (node is JsonObject jsonObject)
            {
                if (!string.IsNullOrEmpty(GetString(jsonObject, nameof(ContentItem.ContentType))))
                {
                    yield return jsonObject;
                }

                foreach (var property in jsonObject)
                {
                    pending.Push(property.Value);
                }
            }
        }
    }

    internal static string GetString(JsonObject jsonObject, string name)
        => GetStrings(jsonObject, name).FirstOrDefault();

    private static IEnumerable<string> GetStrings(JsonObject jsonObject, string name)
        => jsonObject
            .Where(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase))
            .Select(property => property.Value is JsonValue value && value.TryGetValue<string>(out var text) ? text?.Trim() : null)
            .Where(text => text is not null);
}
