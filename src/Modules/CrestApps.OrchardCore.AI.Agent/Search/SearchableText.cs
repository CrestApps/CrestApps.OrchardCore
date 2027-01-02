using System.Text.Json.Nodes;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.AI.Agent.Search;

/// <summary>
/// Makes the text of a content type searchable. Orchard Core puts the title and the body of an item in the full text a
/// search reads. A page made of widgets, or a type with text fields, has its words elsewhere, and would be found by its
/// title only.
/// </summary>
internal static class SearchableText
{
    /// <summary>
    /// The name of the settings of a content type that say what its full text holds.
    /// </summary>
    public const string SettingsName = "FullTextAspectSettings";

    /// <summary>
    /// Gets the settings that add the widgets, the nested items and the text fields of a content type to its full text.
    /// </summary>
    /// <param name="definition">The content type.</param>
    /// <returns>The settings to merge, or <see langword="null"/> when nothing is missing or someone wrote a template already.</returns>
    public static JsonObject GetSettings(ContentTypeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (definition.Settings?[SettingsName] is JsonObject settings &&
            (settings["IncludeFullTextTemplate"]?.ToString() is "true" or "True" || !string.IsNullOrWhiteSpace(settings["FullTextTemplate"]?.ToString())))
        {
            return null;
        }

        var texts = new List<string>();

        foreach (var part in definition.Parts)
        {
            var value = $"ContentItem.Content.{part.Name}";

            if (GetNestedList(part) is { } list)
            {
                texts.Add($"{{{{ {value}.{list} | full_text }}}}");
            }

            foreach (var field in part.PartDefinition?.Fields ?? [])
            {
                var property = field.FieldDefinition?.Name switch
                {
                    "TextField" => "Text",
                    "HtmlField" => "Html",
                    "MarkdownField" => "Markdown",
                    _ => null,
                };

                if (property is not null)
                {
                    texts.Add($"{{{{ {value}.{field.Name}.{property} }}}}");
                }
            }
        }

        return texts.Count == 0
            ? null
            : new JsonObject
            {
                [SettingsName] = new JsonObject
                {
                    ["IncludeFullTextTemplate"] = true,
                    ["FullTextTemplate"] = string.Join('\n', texts),
                },
            };
    }

    /// <summary>
    /// Whether the items of a content type hold other items, whose text is part of theirs.
    /// </summary>
    /// <param name="definition">The content type.</param>
    /// <returns><see langword="true"/> when it has a Flow or a Bag part.</returns>
    public static bool HasNestedItems(ContentTypeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        return definition.Parts.Any(part => GetNestedList(part) is not null);
    }

    private static string GetNestedList(ContentTypePartDefinition part)
        => part.PartDefinition?.Name switch
        {
            "FlowPart" => "Widgets",
            "BagPart" => "ContentItems",
            _ => null,
        };
}
