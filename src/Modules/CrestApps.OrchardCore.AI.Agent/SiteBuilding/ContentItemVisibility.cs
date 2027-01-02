using System.Text.Json.Nodes;
using OrchardCore.Autoroute.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.AI.Agent.SiteBuilding;

/// <summary>
/// Tells from a content item alone whether visitors can find it, and whether its page has more than a title.
/// </summary>
internal static class ContentItemVisibility
{
    // What these hold is drawn at the top of a page or isn't drawn at all.
    private static readonly HashSet<string> _partsWithoutContent = new(StringComparer.OrdinalIgnoreCase)
    {
        "TitlePart",
        "AutoroutePart",
        "AliasPart",
        "CommonPart",
        "ContainedPart",
        "LayerMetadata",
        "LocalizationPart",
        "PublishLaterPart",
        "ArchiveLaterPart",
        "SeoMetaPart",
        "SitemapPart",
    };

    // The fields a page's banner shows under its title.
    private static readonly HashSet<string> _bannerFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Subtitle",
        "Action",
    };

    /// <summary>
    /// Gets whether items of a type have a page with an address of their own.
    /// </summary>
    /// <param name="definition">The content type.</param>
    public static bool HasPage(ContentTypeDefinition definition)
        => !definition.HasStereotype() && HasPart(definition, nameof(AutoroutePart));

    /// <summary>
    /// Gets whether items of a type are shown by something else, such as a list, and by nothing when that is missing.
    /// </summary>
    /// <param name="definition">The content type.</param>
    public static bool NeedsAPlace(ContentTypeDefinition definition)
        => !definition.HasStereotype() && !HasPart(definition, nameof(AutoroutePart)) && definition.IsListable();

    /// <summary>
    /// Gets whether an item is in the list of another one.
    /// </summary>
    /// <param name="contentItem">The item.</param>
    public static bool IsInList(ContentItem contentItem)
        => ((JsonObject)contentItem.Content)["ContainedPart"] is JsonObject contained && !string.IsNullOrEmpty(contained["ListContentItemId"]?.ToString());

    /// <summary>
    /// Gets whether the page of an item has nothing but its title, with the sentence and the button of its banner at most.
    /// </summary>
    /// <param name="contentItem">The item.</param>
    /// <param name="definition">The content type of the item.</param>
    public static bool HasOnlyTitle(ContentItem contentItem, ContentTypeDefinition definition)
    {
        // What a list shows isn't in the item, and a part without values is one that code or a template fills in.
        if (!HasPage(definition) || HasPart(definition, "ListPart"))
        {
            return false;
        }

        var content = (JsonObject)contentItem.Content;

        foreach (var part in definition.Parts.Where(part => !_partsWithoutContent.Contains(part.PartDefinition.Name)))
        {
            if (part.PartDefinition.Name is not ("FlowPart" or "BagPart" or "HtmlBodyPart" or "MarkdownBodyPart" or "LiquidPart") &&
                !part.PartDefinition.Fields.Any())
            {
                // The part of the type itself is there without fields too. Any other one has a job of its own.
                if (!string.Equals(part.PartDefinition.Name, definition.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                continue;
            }

            if (content[part.Name] is JsonObject values &&
                values.Any(value => !_bannerFields.Contains(value.Key) && HasValue(value.Value)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasPart(ContentTypeDefinition definition, string name)
        => definition.Parts.Any(part => part.PartDefinition.Name == name);

    private static bool HasValue(JsonNode node)
        => node switch
        {
            JsonObject values => values.Any(value => HasValue(value.Value)),
            JsonArray items => items.Any(HasValue),
            JsonValue value => !string.IsNullOrWhiteSpace(value.ToString()),
            _ => false,
        };
}
