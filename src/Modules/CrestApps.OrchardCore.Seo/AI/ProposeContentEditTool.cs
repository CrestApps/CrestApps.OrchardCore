using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Replaces one passage of a content item's body (its Markdown or HTML body part) in a draft, for an editor to review
/// and publish. It never publishes.
/// </summary>
internal sealed class ProposeContentEditTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "proposeContentEdit";

    private const int MaximumPassageLength = 20_000;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the content item."
        },
        "find": {
          "type": "string",
          "description": "The exact passage of the body to replace, copied from the body's source (Markdown or HTML). It must occur exactly once. Leave it out to add the replacement at the end of the body."
        },
        "replace": {
          "type": "string",
          "description": "The new passage, in the same format as the body (Markdown or HTML). Leave it out, with find, to read the body's source."
        }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    private const string MarkdownBodyPartName = "MarkdownBodyPart";
    private const string HtmlBodyPartName = "HtmlBodyPart";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Replaces one exact passage of a content item's body (Markdown or HTML body part) in a DRAFT, or adds a passage at the end, for an editor to review and publish. It never publishes. Call it with only contentItemId first to read the body's source: the passage to find must match it exactly once.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemId", "find", "replace"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var contentItemId = ReadText(arguments, "contentItemId");
        var find = ReadRawText(arguments, "find");
        var replace = ReadRawText(arguments, "replace");

        if (string.IsNullOrEmpty(contentItemId))
        {
            return "Give the id of the content item in contentItemId.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is null)
        {
            return $"No content item has the id '{contentItemId}'.";
        }

        var isMarkdown = contentItem.Has(MarkdownBodyPartName);

        if (!isMarkdown && !contentItem.Has(HtmlBodyPartName))
        {
            return "The content item has no Markdown or HTML body part, so its text lives in fields this tool does not edit. Suggest the change to the user instead.";
        }

        var format = isMarkdown ? "Markdown" : "HTML";
        var source = GetBody(contentItem, isMarkdown);

        if (string.IsNullOrEmpty(replace) && string.IsNullOrEmpty(find))
        {
            return ToJson(new
            {
                contentItemId,
                format,
                isDraft = !contentItem.Published,
                source,
            });
        }

        if (replace?.Length > MaximumPassageLength || find?.Length > MaximumPassageLength)
        {
            return $"Passages are limited to {MaximumPassageLength} characters. Replace smaller passages one at a time.";
        }

        string updated;

        if (string.IsNullOrEmpty(find))
        {
            updated = source.TrimEnd() + (isMarkdown ? "\n\n" : "\n") + replace;
        }
        else
        {
            var first = source.IndexOf(find, StringComparison.Ordinal);

            if (first < 0)
            {
                return "The passage to find is not in the body's source. Call this tool with only contentItemId to read the source, then copy the passage exactly.";
            }

            if (source.IndexOf(find, first + find.Length, StringComparison.Ordinal) >= 0)
            {
                return "The passage to find occurs more than once. Include more of the text around it so it occurs exactly once.";
            }

            updated = string.Concat(source.AsSpan(0, first), replace ?? string.Empty, source.AsSpan(first + find.Length));
        }

        contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);

        if (isMarkdown)
        {
            contentItem.Alter<MarkdownBodySource>(MarkdownBodyPartName, part => part.Markdown = updated);
        }
        else
        {
            contentItem.Alter<HtmlBodySource>(HtmlBodyPartName, part => part.Html = updated);
        }

        var errors = await SaveDraftAsync(services, contentItem);

        if (errors.Count > 0)
        {
            return $"The draft was not saved: {string.Join(" ", errors)}";
        }

        return ToJson(new
        {
            saved = "draft",
            contentItemId,
            format,
            editorUrl = await GetEditorPathAsync(services, contentItem),
            message = "Saved to a draft. The published page does not change until an editor reviews and publishes the draft.",
        });
    }

    private static string GetBody(ContentItem contentItem, bool isMarkdown)
        => (isMarkdown
            ? contentItem.Get<MarkdownBodySource>(MarkdownBodyPartName)?.Markdown
            : contentItem.Get<HtmlBodySource>(HtmlBodyPartName)?.Html) ?? string.Empty;

    // Orchard Core's body parts live in modules this one does not reference; these read and write the same JSON.
    private sealed class MarkdownBodySource : ContentPart
    {
        public string Markdown { get; set; }
    }

    private sealed class HtmlBodySource : ContentPart
    {
        public string Html { get; set; }
    }
}
