using System.Text.Json.Nodes;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Finds which field of a content type is its price, its date, its place and so on, by the type of each field and the words
/// in its name.
/// </summary>
internal sealed class ContentCardFields
{
    private static readonly string[] _priceWords = ["price", "cost", "fee", "rate", "fare"];

    private static readonly string[] _dateWords = ["date", "when", "starts", "start", "day"];

    private static readonly string[] _placeWords = ["location", "venue", "place", "where", "city", "room", "address"];

    private static readonly string[] _leadWords = ["subtitle", "tagline", "lead", "intro", "introduction", "summary", "excerpt", "teaser", "subheading", "kicker"];

    private static readonly string[] _descriptionWords = ["description", "details", "notes", "about", "ingredients", "text", "body", "content", "bio"];

    // A machine's value says nothing to a visitor.
    private static readonly string[] _hiddenWords = ["id", "sku", "code", "icon", "css", "class", "color", "colour", "slug", "order", "position", "key", "url", "email", "phone"];

    private ContentCardFields(IReadOnlyList<ContentCardField> all)
    {
        All = all;
        Price = Find(all, ["NumericField", "TextField"], _priceWords);

        // A date that was made a text is still the date of the item, when it can be read.
        Date = Find(all, ["DateTimeField", "DateField"], []) ?? Find(all, ["TextField"], _dateWords);
        Place = Find(all, ["TextField"], _placeWords);
        Lead = Find(all, ["TextField", "HtmlField", "MarkdownField"], _leadWords);
        Description = Find(all, ["TextField", "HtmlField", "MarkdownField"], _descriptionWords) ??
            all.FirstOrDefault(field => field.Type is "HtmlField" or "MarkdownField" && field != Lead);
        Link = Find(all, ["LinkField"], []);

        ContentCardField[] named = [Price, Date, Place, Lead, Description, Link];

        Details = all
            .Where(field => field.Type is "TextField" or "NumericField" or "TimeField" && !named.Contains(field) && !HasWord(field, _hiddenWords))
            .ToArray();
    }

    public IReadOnlyList<ContentCardField> All { get; }

    public ContentCardField Price { get; }

    public ContentCardField Date { get; }

    public ContentCardField Place { get; }

    public ContentCardField Lead { get; }

    public ContentCardField Description { get; }

    public ContentCardField Link { get; }

    public IReadOnlyList<ContentCardField> Details { get; }

    /// <summary>
    /// Reads the fields of a type, in the order its editor shows them.
    /// </summary>
    /// <param name="definition">The type, or <see langword="null"/>.</param>
    public static ContentCardFields Read(ContentTypeDefinition definition)
        => new((definition?.Parts ?? [])
            .SelectMany(part => part.PartDefinition.Fields.Select(field => new ContentCardField(
                part.Name,
                field.Name,
                field.FieldDefinition.Name,
                GetSetting(field, "ContentPartFieldSettings", "DisplayName") is { Length: > 0 } label ? label : field.Name,
                int.TryParse(GetSetting(field, "NumericFieldSettings", "Scale"), out var scale) ? scale : 0)))
            .ToArray());

    private static string GetSetting(ContentPartFieldDefinition field, string group, string name)
        => ((field.Settings as JsonObject)?[group] as JsonObject)?[name]?.ToString();

    // A field named for it comes first. Without words, any field of the type does.
    private static ContentCardField Find(IReadOnlyList<ContentCardField> fields, string[] types, string[] words)
        => fields.Where(field => types.Contains(field.Type)).FirstOrDefault(field => words.Length == 0 || HasWord(field, words));

    private static bool HasWord(ContentCardField field, string[] words)
        => SplitWords(field.Name).Any(word => words.Contains(word, StringComparer.OrdinalIgnoreCase));

    // UnitPrice, unit_price and Unit-Price are the words unit and price; Corporate has no rate in it.
    private static IEnumerable<string> SplitWords(string name)
    {
        var start = 0;

        for (var i = 1; i <= name.Length; i++)
        {
            if (i == name.Length || !char.IsLetterOrDigit(name[i]) || (char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])))
            {
                var word = name[start..i].Trim('_', '-', ' ', '.');
                start = i;

                if (word.Length > 0)
                {
                    yield return word;
                }
            }
        }
    }
}
