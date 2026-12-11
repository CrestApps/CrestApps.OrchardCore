using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Refuses a change that the generic content tool would make to a part a module guards with
/// <see cref="AIContentPartGuardServiceCollectionExtensions.AddAIContentPartGuard"/>: the part's editor applies rules a
/// raw JSON update skips, and the module's own tools change it instead. A payload that leaves the part out, or sends it
/// as it is stored, is not refused, so the item's other parts stay editable.
/// </summary>
internal static class ContentPartGuardCheck
{
    /// <summary>
    /// Checks the parts of a content item payload against the guarded parts.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="definition">The content type of the item.</param>
    /// <param name="payload">The content item JSON the tool was given.</param>
    /// <param name="existing">The stored item, or <see langword="null"/> for a new item.</param>
    /// <returns>The refusal to return, or <see langword="null"/> when no guarded part would change.</returns>
    public static string Check(IServiceProvider services, ContentTypeDefinition definition, JsonObject payload, ContentItem existing)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(payload);

        var options = services.GetService<IOptions<AIContentPartGuardOptions>>()?.Value;

        if (options is null || options.Parts.Count == 0)
        {
            return null;
        }

        JsonObject stored = null;

        foreach (var typePart in definition.Parts)
        {
            if (typePart.PartDefinition is null || !options.Parts.TryGetValue(typePart.PartDefinition.Name, out var guard))
            {
                continue;
            }

            var sent = Get(payload, typePart.Name);

            if (sent is null)
            {
                continue;
            }

            if (existing is not null)
            {
                stored ??= JObject.FromObject(existing) as JsonObject;
            }

            if (IsUnchanged(sent, stored is null ? new JsonObject() : Get(stored, typePart.Name)))
            {
                continue;
            }

            return Describe(services, definition, typePart.Name, guard);
        }

        return null;
    }

    private static string Describe(IServiceProvider services, ContentTypeDefinition definition, string key, AIContentPartGuard guard)
    {
        var toolOptions = services.GetService<IOptions<AIToolDefinitionOptions>>()?.Value;

        // Name only the tools this site has, so the model is never sent to a tool it can't call.
        var tools = guard.ToolNames
            .Where(name => toolOptions is null || toolOptions.TryGetTool(name, out _))
            .ToArray();

        var instead = tools.Length > 0
            ? $"Use {string.Join(" or ", tools)} instead"
            : "Change it on the item's edit page instead";

        return $"Nothing was saved: createOrUpdateContentItem can't change the {key} of a {definition.DisplayName ?? definition.Name} item, because {guard.Reason}. {instead}, or leave {key} out of the content item to change only its other parts.";
    }

    // A part is unchanged when every value the payload sends equals the stored one; values it leaves out are kept,
    // because the content tool merges the payload into the stored item.
    private static bool IsUnchanged(JsonNode sent, JsonNode stored)
    {
        if (sent is null)
        {
            return true;
        }

        if (sent is JsonObject sentObject)
        {
            if (stored is not null && stored is not JsonObject)
            {
                return false;
            }

            var storedObject = stored as JsonObject;

            foreach (var member in sentObject)
            {
                if (!IsUnchanged(member.Value, storedObject is null ? null : Get(storedObject, member.Key)))
                {
                    return false;
                }
            }

            return true;
        }

        return stored is not null && JsonNode.DeepEquals(sent, stored);
    }

    private static JsonNode Get(JsonObject node, string name)
        => node.FirstOrDefault(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
