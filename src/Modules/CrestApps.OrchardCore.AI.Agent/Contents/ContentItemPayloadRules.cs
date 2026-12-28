using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// What the content item JSON of a call may never hold, whoever calls: the same property twice in a different case, which
/// the permission check and Orchard Core could read differently, and content that its content type has no place for. Orchard
/// Core asks for the permission to manage Liquid templates by the parts and fields of the content type, but keeps every
/// part it is given, so Liquid saved in a part the type doesn't have would run once somebody adds that part.
/// </summary>
internal static class ContentItemPayloadRules
{
    // The name of the property that holds the template in a Liquid part, a Liquid field and a Facebook plugin part.
    private const string LiquidName = "Liquid";

    private const string LiquidFieldName = "LiquidField";

    private static readonly string[] _liquidPartNames =
    [
        "LiquidPart",
        "FacebookPluginPart",
    ];

    /// <summary>
    /// Says what the JSON of a content item may not hold.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="definition">The content type of the content item.</param>
    /// <param name="payload">The JSON the tool was given.</param>
    /// <returns>The sentence for the result of the tool, or <see langword="null"/> when nothing is wrong.</returns>
    public static async Task<string> GetErrorAsync(IContentDefinitionManager contentDefinitionManager, ContentTypeDefinition definition, JsonObject payload)
    {
        ArgumentNullException.ThrowIfNull(contentDefinitionManager);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(payload);

        if (RepeatedJsonNames.Find(payload) is { } repeated)
        {
            return $"Nothing was saved: the JSON has the property '{repeated}' twice in the same object, perhaps in different upper and lower case. Give each property once.";
        }

        if (await FindMisplacedContentAsync(contentDefinitionManager, definition, payload) is { } misplaced)
        {
            return $"Nothing was saved: {misplaced}";
        }

        foreach (var nested in ContentItemEditAuthorization.GetNestedItems(payload))
        {
            var contentType = ContentItemEditAuthorization.GetString(nested, nameof(ContentItem.ContentType));
            var nestedDefinition = await contentDefinitionManager.GetTypeDefinitionAsync(contentType);

            var error = nestedDefinition is null
                ? HoldsOwnLiquid(nested, withNestedItems: false) ? $"there is no content type named '{contentType}', so an item of it can't hold Liquid." : null
                : await FindMisplacedContentAsync(contentDefinitionManager, nestedDefinition, nested);

            if (error is not null)
            {
                return $"Nothing was saved: {error}";
            }
        }

        return null;
    }

    /// <summary>
    /// Determines whether the caller of a tool may save the Liquid in some JSON. For a tool whose own rule doesn't ask Orchard
    /// Core to authorize the item with its new content.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="payload">The JSON.</param>
    /// <returns><see langword="true"/> when the JSON has no Liquid, or the caller may manage Liquid templates.</returns>
    public static async Task<bool> MaySaveLiquidAsync(IServiceProvider services, JsonObject payload)
    {
        ArgumentNullException.ThrowIfNull(services);

        return payload is null || !HoldsOwnLiquid(payload, withNestedItems: true) ||
            await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(
                AIToolCallerPrincipal.Get(services) ?? new ClaimsPrincipal(new ClaimsIdentity()),
                Permissions.ManageLiquidTemplates);
    }

    /// <summary>
    /// Finds content that a content type has no place for. The items nested in it are left to the check of their own type.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="definition">The content type of the item.</param>
    /// <param name="item">The JSON of the item.</param>
    /// <returns>The reason, or <see langword="null"/> when everything has a place.</returns>
    internal static async Task<string> FindMisplacedContentAsync(IContentDefinitionManager contentDefinitionManager, ContentTypeDefinition definition, JsonObject item)
    {
        foreach (var (name, value) in item)
        {
            if (value is not (JsonObject or JsonArray))
            {
                continue;
            }

            var typePart = definition.Parts?.FirstOrDefault(part => string.Equals(part.Name, name, StringComparison.OrdinalIgnoreCase));

            if (typePart is null)
            {
                // The parts Orchard Core adds to an item by itself, such as the alignment of a widget in a Flow part, are not
                // attachable: they are never on the content type.
                if (HoldsLiquid(value) || (await contentDefinitionManager.GetPartDefinitionAsync(name))?.IsAttachable() == true)
                {
                    return $"the content type '{definition.Name}' has no part named '{name}'. Leave that part out, or have it added to the content type first.";
                }

                continue;
            }

            if (_liquidPartNames.Contains(typePart.PartDefinition?.Name, StringComparer.OrdinalIgnoreCase) || value is not JsonObject part)
            {
                continue;
            }

            foreach (var (fieldName, fieldValue) in part)
            {
                var isLiquid = string.Equals(fieldName, LiquidName, StringComparison.OrdinalIgnoreCase) && fieldValue is JsonValue || HoldsLiquid(fieldValue);
                var isLiquidField = typePart.PartDefinition?.Fields?.Any(field =>
                    string.Equals(field.Name, fieldName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(field.FieldDefinition?.Name, LiquidFieldName, StringComparison.OrdinalIgnoreCase)) == true;

                if (isLiquid && !isLiquidField)
                {
                    return $"the part '{typePart.Name}' of the content type '{definition.Name}' has no Liquid field named '{fieldName}'.";
                }
            }
        }

        return null;
    }

    private static bool HoldsLiquid(JsonNode node, bool withNestedItems = false)
        => node switch
        {
            JsonArray list => list.Any(item => HoldsLiquid(item, withNestedItems)),
            JsonObject item => (withNestedItems || !IsContentItem(item)) && HoldsOwnLiquid(item, withNestedItems),
            _ => false,
        };

    // A content item nested in the object is left to the check of its own content type, unless it is asked for too.
    private static bool HoldsOwnLiquid(JsonObject item, bool withNestedItems)
        => item.Any(property =>
            string.Equals(property.Key, LiquidName, StringComparison.OrdinalIgnoreCase) && property.Value is JsonValue ||
            HoldsLiquid(property.Value, withNestedItems));

    private static bool IsContentItem(JsonObject item)
        => !string.IsNullOrEmpty(ContentItemEditAuthorization.GetString(item, nameof(ContentItem.ContentType)));
}
