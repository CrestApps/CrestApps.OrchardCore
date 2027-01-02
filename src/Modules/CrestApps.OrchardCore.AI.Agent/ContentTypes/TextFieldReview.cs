using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.AI.Agent.ContentTypes;

/// <summary>
/// Finds new text fields that hold a date or a price by their name. The site can't put such texts in order, tell what is
/// over or write the price in its own way, and the type of a field can't be changed later.
/// </summary>
internal static partial class TextFieldReview
{
    /// <summary>
    /// The argument that says the values aren't always a date or a number.
    /// </summary>
    public const string KeepAsTextArgument = "keepAsText";

    private const string FieldTypeName = "TextField";

    /// <summary>
    /// Checks the new fields of a content type or part.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="partName">The name of the content type or part.</param>
    /// <param name="fields">The fields, as the tools take them.</param>
    /// <returns>What to change, or <see langword="null"/>.</returns>
    public static async Task<string> FindProblemAsync(IContentDefinitionManager contentDefinitionManager, string partName, IEnumerable<JsonObject> fields)
    {
        var dates = new List<string>();
        var prices = new List<string>();

        foreach (var field in fields)
        {
            var name = GetString(field, "name");
            var displayName = GetString(field, "displayName");

            if (!string.Equals(GetString(field, "fieldType"), FieldTypeName, StringComparison.OrdinalIgnoreCase) || KeepsText(field))
            {
                continue;
            }

            if (IsDate(name) || IsDate(displayName))
            {
                dates.Add(name ?? displayName);
            }
            else if (EndsInPrice(name) || EndsInPrice(displayName))
            {
                prices.Add(name ?? displayName);
            }
        }

        if (dates.Count + prices.Count == 0)
        {
            return null;
        }

        // A field the part has already keeps its type, whatever the call says.
        var known = (string.IsNullOrWhiteSpace(partName) ? null : await contentDefinitionManager.GetPartDefinitionAsync(partName.Trim()))?.Fields
            .Select(field => field.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];

        dates.RemoveAll(known.Contains);
        prices.RemoveAll(known.Contains);

        if (dates.Count + prices.Count == 0)
        {
            return null;
        }

        var problem = "Nothing was changed, because a field can't get another type later.";

        if (dates.Count > 0)
        {
            problem += $" Make {string.Join(", ", dates)} a DateTimeField, or a DateField when there is no time: as a text, the site can't sort by it or tell what is over.";
        }

        if (prices.Count > 0)
        {
            problem += $" Make {string.Join(", ", prices)} a NumericField with Scale 2: as a text, the site can't sort by it or write it with its currency.";
        }

        return $"{problem} Only when the values aren't always one, such as 'Every Friday' or 'Market price', give the field {KeepAsTextArgument} true.";
    }

    // Date, StartDate, DateTime and Date/time, but not DateNote.
    private static bool IsDate(string name)
        => GetWords(name) is { Length: > 0 } words &&
            (Is(words[^1], "date") || Is(words[^1], "datetime") || (words.Length > 1 && Is(words[^1], "time") && Is(words[^2], "date")));

    private static bool EndsInPrice(string name)
        => GetWords(name) is { Length: > 0 } words && NumericFieldScale.IsPrice(words[^1]);

    private static bool Is(string word, string other)
        => word.Equals(other, StringComparison.OrdinalIgnoreCase);

    private static string[] GetWords(string name)
        => name is null ? [] : [.. WordPattern().Matches(name).Select(match => match.Value)];

    private static bool KeepsText(JsonObject field)
        => field[KeepAsTextArgument] is JsonValue value &&
            (value.TryGetValue<bool>(out var keeps) ? keeps : bool.TryParse(value.ToString(), out keeps) && keeps);

    private static string GetString(JsonObject field, string name)
        => field[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    [GeneratedRegex("[A-Z]?[a-z]+|[A-Z]+(?![a-z])")]
    private static partial Regex WordPattern();
}
