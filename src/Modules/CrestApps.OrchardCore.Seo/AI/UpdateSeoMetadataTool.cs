using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Seo.Models;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Writes a new page title and meta description to a draft of a content item's SEO meta part. It never publishes.
/// </summary>
internal sealed class UpdateSeoMetadataTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateSeoMetadata";

    internal const int MaximumTitleLength = 70;
    internal const int MaximumDescriptionLength = 200;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the content item."
        },
        "title": {
          "type": "string",
          "description": "The new page title for search results, best 30 to 60 characters, at most 70."
        },
        "description": {
          "type": "string",
          "description": "The new meta description, best 70 to 160 characters, at most 200."
        }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Saves a new page title and/or meta description to a DRAFT of a content item's SEO meta data, for an editor to review and publish. It never publishes and never changes the published page. Give only the values to change.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemId", "title", "description"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var contentItemId = ReadText(arguments, "contentItemId");
        var title = ReadText(arguments, "title");
        var description = ReadText(arguments, "description");

        if (string.IsNullOrEmpty(contentItemId))
        {
            return "Give the id of the content item in contentItemId.";
        }

        if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(description))
        {
            return "Give a new title, a new description, or both.";
        }

        if (title?.Length > MaximumTitleLength)
        {
            return $"The title has {title.Length} characters; search results cut titles after about 60. Give one of at most {MaximumTitleLength}.";
        }

        if (description?.Length > MaximumDescriptionLength)
        {
            return $"The description has {description.Length} characters; search results cut descriptions after about 160. Give one of at most {MaximumDescriptionLength}.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is null)
        {
            return $"No content item has the id '{contentItemId}'.";
        }

        if (!await HasPartAsync(services, contentItem.ContentType, nameof(SeoMetaPart)))
        {
            return $"The content type '{contentItem.ContentType}' has no SEO meta part, so its title and description come from its own fields. Add the SEO part to the type, or change the title with the content tools.";
        }

        contentItem = await contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);
        contentItem.Alter<SeoMetaPart>(part =>
        {
            if (!string.IsNullOrEmpty(title))
            {
                part.PageTitle = title;
            }

            if (!string.IsNullOrEmpty(description))
            {
                part.MetaDescription = description;
            }
        });

        var errors = await SaveDraftAsync(services, contentItem);

        if (errors.Count > 0)
        {
            return $"The draft was not saved: {string.Join(" ", errors)}";
        }

        var notes = new List<string>();

        if (title is { Length: < 30 })
        {
            notes.Add($"The title has {title.Length} characters; 30 to 60 use the space search results give.");
        }

        if (description is { Length: < 70 })
        {
            notes.Add($"The description has {description.Length} characters; 70 to 160 use the space search results give.");
        }

        return ToJson(new
        {
            saved = "draft",
            contentItemId,
            title,
            description,
            editorUrl = await GetEditorPathAsync(services, contentItem),
            notes = notes.Count == 0 ? null : notes,
            message = "Saved to a draft. The published page does not change until an editor reviews and publishes the draft.",
        });
    }
}
