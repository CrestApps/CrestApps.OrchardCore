using System.Text.Json;
using System.Text.Json.Nodes;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Reads and writes the content fields a product's editor shows besides its Product part: the title (Title part), the
/// description (the HTML or Markdown body part) and the images (the type's first media field, which the shop's gallery
/// shows). The fields are found on the product's content type, so a type without one has no such field.
/// </summary>
internal static class ProductContentFields
{
    private const string TitlePartName = "TitlePart";
    private const string HtmlBodyPartName = "HtmlBodyPart";
    private const string MarkdownBodyPartName = "MarkdownBodyPart";
    private const string MediaFieldName = "MediaField";

    /// <summary>
    /// Finds the Title part of a content type and whether its title is typed in.
    /// </summary>
    /// <param name="type">The content type.</param>
    /// <returns>The title, or <see langword="null"/> when the type has no Title part.</returns>
    public static ProductTitleField FindTitle(ContentTypeDefinition type)
    {
        var typePart = type?.Parts.FirstOrDefault(part => part.PartDefinition?.Name == TitlePartName);

        if (typePart is null)
        {
            return null;
        }

        // TitlePartOptions: Editable (0), EditableRequired (1), GeneratedDisabled (2), GeneratedHidden (3).
        var options = typePart.Settings?["TitlePartSettings"]?["Options"];
        var value = options is JsonValue number && number.TryGetValue<int>(out var index)
            ? index
            : options?.ToString() switch
            {
                "EditableRequired" => 1,
                "GeneratedDisabled" => 2,
                "GeneratedHidden" => 3,
                _ => 0,
            };

        return new ProductTitleField(typePart.Name, value is 0 or 1, value == 1);
    }

    /// <summary>
    /// Finds the body part that holds a content type's description: an HTML body or a Markdown body.
    /// </summary>
    /// <param name="type">The content type.</param>
    /// <returns>The description, or <see langword="null"/> when the type has no body part.</returns>
    public static ProductDescriptionField FindDescription(ContentTypeDefinition type)
    {
        var typePart = type?.Parts.FirstOrDefault(part => part.PartDefinition?.Name is HtmlBodyPartName or MarkdownBodyPartName);

        if (typePart is null)
        {
            return null;
        }

        var isHtml = typePart.PartDefinition.Name == HtmlBodyPartName;
        var sanitize = typePart.Settings?[isHtml ? "HtmlBodyPartSettings" : "MarkdownBodyPartSettings"]?["SanitizeHtml"] is not JsonValue flag || !flag.TryGetValue<bool>(out var value) || value;

        return new ProductDescriptionField(typePart.Name, isHtml ? "Html" : "Markdown", isHtml, sanitize);
    }

    /// <summary>
    /// Finds the media field that holds a content type's images: the first media field of its parts.
    /// </summary>
    /// <param name="type">The content type.</param>
    /// <returns>The images field, or <see langword="null"/> when the type has no media field.</returns>
    public static ProductImagesField FindImages(ContentTypeDefinition type)
    {
        foreach (var typePart in type?.Parts ?? [])
        {
            var field = typePart.PartDefinition?.Fields.FirstOrDefault(entry => entry.FieldDefinition?.Name == MediaFieldName);

            if (field is null)
            {
                continue;
            }

            var settings = field.Settings?["MediaFieldSettings"];

            return new ProductImagesField(typePart.Name, field.Name, ReadFlag(settings?["Multiple"], true), ReadFlag(settings?["Required"], false));
        }

        return null;
    }

    /// <summary>
    /// Reads a text property of a part of a content item.
    /// </summary>
    /// <param name="item">The content item.</param>
    /// <param name="partName">The part's name on the type.</param>
    /// <param name="property">The property.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public static string ReadText(ContentItem item, string partName, string property)
        => Content(item)[partName]?[property] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>
    /// Writes a text property of a part of a content item.
    /// </summary>
    /// <param name="item">The content item.</param>
    /// <param name="partName">The part's name on the type.</param>
    /// <param name="property">The property.</param>
    /// <param name="text">The text, or <see langword="null"/> to clear it.</param>
    public static void WriteText(ContentItem item, string partName, string property, string text)
        => GetOrAddPart(item, partName)[property] = text;

    /// <summary>
    /// Reads the media paths of an images field.
    /// </summary>
    /// <param name="item">The content item.</param>
    /// <param name="field">The images field.</param>
    /// <returns>The media library paths.</returns>
    public static List<string> ReadImages(ContentItem item, ProductImagesField field)
        => ReadStrings(Content(item)[field.PartName]?[field.FieldName]?["Paths"]);

    /// <summary>
    /// Writes the media paths of an images field, keeping the text of each image that stays.
    /// </summary>
    /// <param name="item">The content item.</param>
    /// <param name="field">The images field.</param>
    /// <param name="paths">The media library paths.</param>
    public static void WriteImages(ContentItem item, ProductImagesField field, IReadOnlyList<string> paths)
    {
        var part = GetOrAddPart(item, field.PartName);

        if (part[field.FieldName] is not JsonObject media)
        {
            media = [];
            part[field.FieldName] = media;
        }

        var oldPaths = ReadStrings(media["Paths"]);
        var oldTexts = ReadStrings(media["MediaTexts"]);
        var texts = paths.Select(path => oldPaths.IndexOf(path) is var index and >= 0 && index < oldTexts.Count ? oldTexts[index] : string.Empty);

        media["Paths"] = new JsonArray([.. paths.Select(path => (JsonNode)JsonValue.Create(path))]);
        media["MediaTexts"] = new JsonArray([.. texts.Select(text => (JsonNode)JsonValue.Create(text))]);
    }

    private static JsonObject Content(ContentItem item)
        => (JsonObject)item.Content;

    private static JsonObject GetOrAddPart(ContentItem item, string partName)
    {
        var content = Content(item);

        if (content[partName] is JsonObject part)
        {
            return part;
        }

        part = [];
        content[partName] = part;

        return part;
    }

    private static List<string> ReadStrings(JsonNode node)
        => node is JsonArray array
            ? [.. array.Select(entry => entry is JsonValue value && value.TryGetValue<string>(out var text) ? text : null).Where(text => text is not null)]
            : [];

    private static bool ReadFlag(JsonNode node, bool fallback)
        => node is JsonValue value && value.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? value.GetValue<bool>() : fallback;
}

/// <summary>
/// A product type's Title part.
/// </summary>
/// <param name="PartName">The part's name on the type.</param>
/// <param name="IsEditable">Whether the title is typed in, not made from a pattern.</param>
/// <param name="IsRequired">Whether a title is required.</param>
internal sealed record ProductTitleField(string PartName, bool IsEditable, bool IsRequired);

/// <summary>
/// A product type's description: an HTML or a Markdown body part.
/// </summary>
/// <param name="PartName">The part's name on the type.</param>
/// <param name="Property">The property the text is kept in: Html or Markdown.</param>
/// <param name="IsHtml">Whether the description is HTML.</param>
/// <param name="Sanitize">Whether the part's editor sanitizes what is typed in.</param>
internal sealed record ProductDescriptionField(string PartName, string Property, bool IsHtml, bool Sanitize);

/// <summary>
/// A product type's images: its first media field.
/// </summary>
/// <param name="PartName">The name of the part the field is on.</param>
/// <param name="FieldName">The field's name.</param>
/// <param name="Multiple">Whether the field holds more than one image.</param>
/// <param name="Required">Whether the field needs an image.</param>
internal sealed record ProductImagesField(string PartName, string FieldName, bool Multiple, bool Required);
