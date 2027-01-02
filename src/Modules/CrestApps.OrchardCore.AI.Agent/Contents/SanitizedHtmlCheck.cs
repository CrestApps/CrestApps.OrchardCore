using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Infrastructure.Html;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Says what the site takes out of the HTML of a content item when it shows it. Orchard Core stores the HTML as it is and
/// sanitizes it on display, so without this a form or an embedded map is saved without an error and is missing on the page.
/// </summary>
internal static partial class SanitizedHtmlCheck
{
    private const string HtmlName = "Html";

    /// <summary>
    /// Compares the HTML in the JSON of a content item, and in the items nested in it, with what the site shows of it.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="payload">The JSON of the content item.</param>
    /// <param name="contentType">The content type of the content item.</param>
    /// <returns>A sentence for the result of the tool, or <see langword="null"/> when nothing is taken out.</returns>
    public static async Task<string> GetNoteAsync(IServiceProvider services, JsonObject payload, string contentType)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(payload);

        if (services.GetService<IHtmlSanitizerService>() is not { } sanitizer ||
            services.GetService<IContentDefinitionManager>() is not { } contentDefinitionManager)
        {
            return null;
        }

        var places = new List<string>();
        var hasForm = false;

        await AddAsync(payload, contentType);

        foreach (var nested in ContentItemEditAuthorization.GetNestedItems(payload))
        {
            await AddAsync(nested, ContentItemEditAuthorization.GetString(nested, nameof(ContentItem.ContentType)));
        }

        if (places.Count == 0)
        {
            return null;
        }

        var note = $"Not everything in the HTML will show. The site takes these out when it shows the page: {string.Join("; ", places)}. Do not tell the user that they are on the page.";

        return hasForm
            ? note + " A form cannot be written as HTML: add it with addFormToContentItem, which makes one that works."
            : note;

        async Task AddAsync(JsonObject item, string typeName)
        {
            var definition = string.IsNullOrEmpty(typeName) ? null : await contentDefinitionManager.GetTypeDefinitionAsync(typeName);

            foreach (var part in definition?.Parts ?? [])
            {
                if (Get(item, part.Name) is not JsonObject content)
                {
                    continue;
                }

                if (part.PartDefinition?.Name == "HtmlBodyPart")
                {
                    Compare(part.Name, content, part.Settings, "HtmlBodyPartSettings");
                }

                foreach (var field in part.PartDefinition?.Fields ?? [])
                {
                    if (field.FieldDefinition?.Name == "HtmlField" && Get(content, field.Name) is JsonObject fieldContent)
                    {
                        Compare($"{part.Name}.{field.Name}", fieldContent, field.Settings, "HtmlFieldSettings");
                    }
                }
            }
        }

        void Compare(string place, JsonObject content, JsonObject settings, string settingsName)
        {
            if (Get(content, HtmlName) is not JsonValue value || !value.TryGetValue<string>(out var html) || string.IsNullOrWhiteSpace(html))
            {
                return;
            }

            // Sanitizing is on unless the settings turn it off.
            if ((settings?[settingsName] as JsonObject)?["SanitizeHtml"] is JsonValue sanitizes && sanitizes.TryGetValue<bool>(out var isOn) && !isOn)
            {
                return;
            }

            var removed = GetRemoved(html, sanitizer.Sanitize(html));

            if (removed.Count > 0)
            {
                places.Add($"{string.Join(", ", removed)} (in {place})");
                hasForm |= removed.Any(name => name is "<form>" or "<input>" or "<textarea>" or "<select>" or "<button>");
            }
        }
    }

    /// <summary>
    /// Gets the elements and attributes that are in some HTML and not, or not as often, in what is left of it.
    /// </summary>
    /// <param name="html">The HTML that was saved.</param>
    /// <param name="sanitized">The HTML that is shown.</param>
    /// <returns>The names, elements first, such as <c>&lt;form&gt;</c> and <c>the attribute onclick</c>.</returns>
    internal static IReadOnlyList<string> GetRemoved(string html, string sanitized)
    {
        var before = Count(html);
        var after = Count(sanitized);

        return before
            .Where(name => after.GetValueOrDefault(name.Key) < name.Value)
            .OrderBy(name => name.Key.StartsWith('<') ? 0 : 1)
            .ThenBy(name => name.Key, StringComparer.Ordinal)
            .Select(name => name.Key.StartsWith('<') ? name.Key : $"the attribute {name.Key}")
            .ToArray();
    }

    private static Dictionary<string, int> Count(string html)
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (Match tag in TagPattern().Matches(CommentPattern().Replace(html ?? string.Empty, string.Empty)))
        {
            Add($"<{tag.Groups[1].Value.ToLowerInvariant()}>");

            foreach (Match attribute in AttributePattern().Matches(tag.Groups[2].Value))
            {
                Add(attribute.Groups[1].Value.ToLowerInvariant());
            }
        }

        return names;

        void Add(string name)
            => names[name] = names.GetValueOrDefault(name) + 1;
    }

    private static JsonNode Get(JsonObject item, string name)
        => item.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"<([a-z][a-z0-9-]*)((?:\s+|/|[^\s""'<>]+|""[^""]*""|'[^']*')*)>", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"([a-z_:@][-a-z0-9_:.@]*)(?:\s*=\s*(?:""[^""]*""|'[^']*'|[^\s""']+))?", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex AttributePattern();
}
