using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Checks the parts a caller sends for an item that a tool has already authorized, such as a settings group or a layer
/// widget, so the parts change that item and nothing else.
/// </summary>
internal static class ContentPartsGuard
{
    /// <summary>
    /// Finds why the parts can't be applied: a name that is not a part of the type, or a nested item with an id the
    /// stored item doesn't have. Call it before the parts are prepared.
    /// </summary>
    /// <param name="definition">The content type of the item.</param>
    /// <param name="parts">The parts the caller sent, keyed by part name.</param>
    /// <param name="stored">The item as it is stored now, or a new one.</param>
    /// <returns>The reason, or <see langword="null"/> when the parts can be applied.</returns>
    public static string FindProblem(ContentTypeDefinition definition, JsonObject parts, ContentItem stored)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(stored);

        if (parts is null)
        {
            return null;
        }

        var partNames = definition.Parts.Select(part => part.Name).ToArray();
        var unknown = parts.Select(part => part.Key).FirstOrDefault(name => !partNames.Contains(name, StringComparer.Ordinal));

        if (unknown is not null)
        {
            return $"'{unknown}' is not a part of '{definition.Name}'. Its parts are: {string.Join(", ", partNames)}.";
        }

        // Only the items nested in the stored item may be named by id; the stored item's own id is not one of them.
        var known = GetContentItemIds(JObject.FromObject(stored).Where(property => property.Value is JsonObject or JsonArray).Select(property => property.Value))
            .ToHashSet(StringComparer.Ordinal);
        var foreign = GetContentItemIds(parts.Select(part => part.Value)).FirstOrDefault(id => !known.Contains(id));

        return foreign is null
            ? null
            : $"'{foreign}' is not the ID of an item nested in '{definition.Name}'. Use the IDs of the nested items it has, and leave ContentItemId out of a new one.";
    }

    /// <summary>
    /// Gets whether the content of an item is closed to the caller whatever their other permissions, as Orchard Core does
    /// for Liquid, nested items included, without Manage Liquid templates. For an item whose own permission is not
    /// <see cref="CommonPermissions.EditContent"/>, such as a settings group. Call it on the prepared item.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="item">The item with the caller's parts applied.</param>
    /// <returns><see langword="true"/> when the caller may not save this content.</returns>
    public static async Task<bool> IsContentRefusedAsync(IServiceProvider services, ContentItem item)
    {
        var result = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(
            AgentToolAuthorization.GetCaller(services),
            item,
            [new PermissionRequirement(CommonPermissions.EditContent)]);

        // Not holding Edit content is fine here; a handler that failed the check on purpose is not.
        return result.Failure?.FailCalled == true;
    }

    private static IEnumerable<string> GetContentItemIds(IEnumerable<JsonNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (node is JsonArray array)
            {
                foreach (var id in GetContentItemIds(array))
                {
                    yield return id;
                }
            }
            else if (node is JsonObject item)
            {
                foreach (var property in item)
                {
                    if (string.Equals(property.Key, nameof(ContentItem.ContentItemId), StringComparison.OrdinalIgnoreCase) &&
                        property.Value is JsonValue value &&
                        !string.IsNullOrWhiteSpace(value.ToString()))
                    {
                        yield return value.ToString();
                    }
                }

                foreach (var id in GetContentItemIds(item.Select(property => property.Value)))
                {
                    yield return id;
                }
            }
        }
    }
}
