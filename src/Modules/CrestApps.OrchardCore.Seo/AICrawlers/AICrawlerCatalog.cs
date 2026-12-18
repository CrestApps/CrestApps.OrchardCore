using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Adds the AI crawlers the module knows to <see cref="AICrawlerOptions"/>. Sites and modules add others with
/// <c>services.Configure&lt;AICrawlerOptions&gt;(...)</c>.
/// </summary>
/// <remarks>
/// The list follows the crawler pages the companies publish. Crawlers change, so it is a starting point that options
/// extend, not a closed list.
/// </remarks>
internal sealed class AICrawlerCatalog : IConfigureOptions<AICrawlerOptions>
{
    /// <summary>
    /// Gets the AI crawlers the module knows.
    /// </summary>
    public static IReadOnlyList<AICrawler> Known { get; } =
    [
        Crawler("OAI-SearchBot", "OpenAI", AICrawlerPurpose.Search, "https://platform.openai.com/docs/bots"),
        Crawler("ChatGPT-User", "OpenAI", AICrawlerPurpose.UserFetch, "https://platform.openai.com/docs/bots"),
        Crawler("GPTBot", "OpenAI", AICrawlerPurpose.Training, "https://platform.openai.com/docs/bots"),
        Crawler("Claude-SearchBot", "Anthropic", AICrawlerPurpose.Search, "https://support.anthropic.com/en/articles/8896518"),
        Crawler("Claude-User", "Anthropic", AICrawlerPurpose.UserFetch, "https://support.anthropic.com/en/articles/8896518"),
        Crawler("ClaudeBot", "Anthropic", AICrawlerPurpose.Training, "https://support.anthropic.com/en/articles/8896518"),
        Crawler("PerplexityBot", "Perplexity", AICrawlerPurpose.Search, "https://docs.perplexity.ai/guides/bots"),
        Crawler("Perplexity-User", "Perplexity", AICrawlerPurpose.UserFetch, "https://docs.perplexity.ai/guides/bots"),
        Crawler("MistralAI-User", "Mistral AI", AICrawlerPurpose.UserFetch, null),
        Crawler("Google-Extended", "Google", AICrawlerPurpose.UseToken, "https://developers.google.com/search/docs/crawling-indexing/google-common-crawlers"),
        Crawler("Applebot-Extended", "Apple", AICrawlerPurpose.UseToken, "https://support.apple.com/en-us/119829"),
        Crawler("CCBot", "Common Crawl", AICrawlerPurpose.Training, "https://commoncrawl.org/ccbot"),
        Crawler("meta-externalagent", "Meta", AICrawlerPurpose.Training, "https://developers.facebook.com/docs/sharing/webmasters/web-crawlers"),
        Crawler("Bytespider", "ByteDance", AICrawlerPurpose.Training, null),
        Crawler("Amazonbot", "Amazon", AICrawlerPurpose.Training, "https://developer.amazon.com/amazonbot"),
    ];

    /// <inheritdoc/>
    public void Configure(AICrawlerOptions options)
    {
        foreach (var crawler in Known)
        {
            if (!options.Crawlers.Any(existing => string.Equals(existing.UserAgent, crawler.UserAgent, StringComparison.OrdinalIgnoreCase)))
            {
                options.Crawlers.Add(crawler);
            }
        }
    }

    private static AICrawler Crawler(string userAgent, string owner, AICrawlerPurpose purpose, string documentationUrl)
        => new()
        {
            UserAgent = userAgent,
            Owner = owner,
            Purpose = purpose,
            DocumentationUrl = documentationUrl,
        };
}
