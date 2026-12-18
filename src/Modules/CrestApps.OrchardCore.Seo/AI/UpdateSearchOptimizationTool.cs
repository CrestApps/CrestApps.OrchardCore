using System.Text.Json;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Writes the focus keyphrase, the target questions or the cornerstone flag to a draft of a content item's Search
/// Optimization part. It never publishes.
/// </summary>
internal sealed class UpdateSearchOptimizationTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateSearchOptimization";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the content item."
        },
        "focusKeyphrase": {
          "type": "string",
          "description": "The phrase the page should rank for."
        },
        "relatedKeyphrases": {
          "type": "array",
          "items": { "type": "string" },
          "description": "Other phrases the page should rank for, at most 10. Replaces the current list."
        },
        "targetQuestions": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The questions the page answers, at most 20. Replaces the current list."
        },
        "cornerstone": {
          "type": "boolean",
          "description": "Whether the page is one of the site's main pages on its topic, which raises the word count expected."
        },
        "excludeFromAI": {
          "type": "boolean",
          "description": "Whether the page is left out of llms.txt and its Markdown copy, and asks AI crawlers not to use it."
        },
        "excludeFromAudits": {
          "type": "boolean",
          "description": "Whether the page is left out of SEO audits and their scores, such as a thank-you page."
        }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Saves the focus keyphrase, related keyphrases, target questions, cornerstone flag, and whether the page is excluded from AI or from SEO audits, to a DRAFT of a content item's Search Optimization part. It never publishes; the change applies once an editor publishes the draft. Give only the values to change.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemId", "focusKeyphrase", "relatedKeyphrases", "targetQuestions", "cornerstone", "excludeFromAI", "excludeFromAudits"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var contentItemId = ReadText(arguments, "contentItemId");
        var keyphrase = ReadText(arguments, "focusKeyphrase");
        var questions = ReadTexts(arguments, "targetQuestions");
        var related = ReadTexts(arguments, "relatedKeyphrases");
        var cornerstone = ReadBoolean(arguments, "cornerstone");
        var excludeFromAI = ReadBoolean(arguments, "excludeFromAI");
        var excludeFromAudits = ReadBoolean(arguments, "excludeFromAudits");

        if (string.IsNullOrEmpty(contentItemId))
        {
            return "Give the id of the content item in contentItemId.";
        }

        if (keyphrase is null && related is null && questions is null && cornerstone is null && excludeFromAI is null && excludeFromAudits is null)
        {
            return "Give at least one value to change: focusKeyphrase, relatedKeyphrases, targetQuestions, cornerstone, excludeFromAI or excludeFromAudits.";
        }

        if (keyphrase?.Length > 100)
        {
            return "The focus keyphrase is too long; give a phrase of at most 100 characters.";
        }

        if (related?.Count > 10 || related?.Any(phrase => phrase.Length > 100) == true)
        {
            return "Give at most 10 related keyphrases of at most 100 characters each.";
        }

        if (questions?.Count > 20 || questions?.Any(question => question.Length > 300) == true)
        {
            return "Give at most 20 target questions of at most 300 characters each.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is null)
        {
            return $"No content item has the id '{contentItemId}'.";
        }

        if (!await HasPartAsync(services, contentItem.ContentType, nameof(SearchOptimizationPart)))
        {
            return $"The content type '{contentItem.ContentType}' has no Search Optimization part. Ask an administrator to add it to the type (Content Definition > Content Types).";
        }

        contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);
        contentItem.Alter<SearchOptimizationPart>(part =>
        {
            if (keyphrase is not null)
            {
                part.FocusKeyphrase = keyphrase;
            }

            if (questions is not null)
            {
                part.TargetQuestions = questions.ToArray();
            }

            if (related is not null)
            {
                part.RelatedKeyphrases = related.ToArray();
            }

            if (cornerstone is not null)
            {
                part.Cornerstone = cornerstone.Value;
            }

            part.ExcludeFromAI = excludeFromAI ?? part.ExcludeFromAI;
            part.ExcludeFromAudits = excludeFromAudits ?? part.ExcludeFromAudits;
        });

        var errors = await SaveDraftAsync(services, contentItem);

        if (errors.Count > 0)
        {
            return $"The draft was not saved: {string.Join(" ", errors)}";
        }

        return ToJson(new
        {
            saved = "draft",
            contentItemId,
            editorUrl = await GetEditorPathAsync(services, contentItem),
            message = excludeFromAudits == true
                ? "Saved to a draft. The page leaves the audits once an editor publishes the draft."
                : "Saved to a draft. The audit uses the new values after an editor publishes the draft.",
        });
    }
}
