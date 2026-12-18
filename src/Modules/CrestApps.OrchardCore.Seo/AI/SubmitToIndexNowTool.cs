using System.Text.Json;
using CrestApps.OrchardCore.Seo.IndexNow;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Sends pages of the site to IndexNow now, so search engines crawl them again soon, such as after the published fixes
/// of an audit.
/// </summary>
internal sealed class SubmitToIndexNowTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "submitToIndexNow";

    internal const int MaximumPages = 100;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemIds": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The ids of published content items whose pages to send, at most 100."
        },
        "urls": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The addresses of pages of this site to send, at most 100."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sends up to 100 pages of this site, by content item id or URL, to the IndexNow endpoint now, so search engines such as Bing crawl them again soon. Needs IndexNow turned on and a public base URL. Published pages are sent on their own when IndexNow is on; use this after a change that did not publish a page, or to send pages again.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["contentItemIds", "urls"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var ids = ReadTexts(arguments, "contentItemIds") ?? [];
        var given = ReadTexts(arguments, "urls") ?? [];

        if (ids.Count + given.Count == 0)
        {
            return "Give the pages to send in contentItemIds or urls.";
        }

        if (ids.Count + given.Count > MaximumPages)
        {
            return $"Give at most {MaximumPages} pages at a time.";
        }

        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<IndexNowSettings>();

        if (!settings.Enabled)
        {
            return "IndexNow is turned off. Turn it on with configureIndexNow first.";
        }

        var resolver = services.GetRequiredService<ContentItemUrlResolver>();
        var baseUrl = await resolver.GetBaseUrlAsync();

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var site) || site.IsLoopback)
        {
            return "Nothing was sent: the site has no public base URL (Settings > General), so search engines could not read the IndexNow key file.";
        }

        var urls = new List<string>();
        var skipped = new List<string>();
        var items = (await services.GetRequiredService<IContentManager>().GetAsync(ids, VersionOptions.Published))
            .ToDictionary(item => item.ContentItemId, StringComparer.Ordinal);

        foreach (var id in ids)
        {
            if (items.TryGetValue(id, out var item) && await resolver.GetUrlAsync(item) is { } url)
            {
                urls.Add(url);
            }
            else
            {
                skipped.Add(id);
            }
        }

        foreach (var text in given)
        {
            var url = Uri.TryCreate(text, UriKind.Absolute, out var absolute) && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps)
                ? text
                : text.Contains("://", StringComparison.Ordinal) || text.StartsWith("//", StringComparison.Ordinal)
                    ? null
                    : $"{baseUrl.TrimEnd('/')}/{text.TrimStart('/')}";

            if (url is not null && IndexNowClient.GetSiteUrls([url], site.Host).Count == 1)
            {
                urls.Add(url);
            }
            else
            {
                skipped.Add(text);
            }
        }

        urls = urls.Distinct(StringComparer.Ordinal).ToList();

        if (urls.Count == 0)
        {
            return "Nothing was sent: none of the pages is a published page of this site.";
        }

        var accepted = await services.GetRequiredService<IndexNowClient>().SubmitAsync(urls, cancellationToken);

        return ToJson(new
        {
            sent = urls,
            accepted,
            skipped = skipped.Count == 0 ? null : skipped,
            message = accepted == urls.Count
                ? "IndexNow accepted the pages. Search engines crawl them when they choose; that is usually within days."
                : "IndexNow did not accept every page; the site's log says why.",
        });
    }
}
