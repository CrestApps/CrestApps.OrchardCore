using System.Text.Json;
using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Reads a content item's published page the way search engines and AI crawlers do: its head tags, its headings,
/// its JSON-LD and the Markdown of its main content.
/// </summary>
internal sealed class GetPageMarkdownTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getPageMarkdown";

    private const int MaximumMarkdownLength = 40_000;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the content item."
        }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads a content item's published page as crawlers see it: the title, meta description, canonical URL, headings, link counts, JSON-LD and the main content as Markdown. Read it before suggesting changes to the text.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemId"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var contentItemId = ReadText(arguments, "contentItemId");

        if (string.IsNullOrEmpty(contentItemId))
        {
            return "Give the id of the content item in contentItemId.";
        }

        var contentItem = await services.GetRequiredService<IContentManager>().GetAsync(contentItemId, VersionOptions.Published);

        if (contentItem is null)
        {
            return $"No published content item has the id '{contentItemId}', so it has no page to read.";
        }

        var resolver = services.GetRequiredService<ContentItemUrlResolver>();
        var baseUrl = await resolver.GetBaseUrlAsync();
        var url = await resolver.GetUrlAsync(contentItem);

        if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(url))
        {
            return "The page has no URL to read: the site has no base URL (Settings > General) or the content item has no route.";
        }

        var page = await services.GetRequiredService<SeoPageReader>().ReadAsync(url, baseUrl, cancellationToken);

        if (page.StatusCode != 200)
        {
            return $"The page {url} answered with HTTP status {page.StatusCode}, so there is nothing to read.";
        }

        var markdown = page.Markdown ?? string.Empty;
        var truncated = markdown.Length > MaximumMarkdownLength;

        return ToJson(new
        {
            contentItemId,
            url = page.FinalUrl ?? url,
            language = page.Language,
            title = page.Title,
            metaDescription = page.MetaDescription,
            metaRobots = page.MetaRobots,
            canonical = page.Canonical,
            headings = page.Headings.Select(heading => new { level = heading.Level, text = heading.Text }),
            links = new
            {
                internalLinks = page.Links.Count(link => link.Internal && link.InMainContent),
                externalLinks = page.Links.Count(link => !link.Internal && link.InMainContent),
            },
            images = page.Images.Count,
            imagesWithoutAlt = page.Images.Count(image => !image.Decorative && string.IsNullOrWhiteSpace(image.Alt)),
            jsonLd = page.JsonLd,
            markdown = truncated ? markdown[..MaximumMarkdownLength] : markdown,
            truncated,
        });
    }
}
