namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// A crawler, or an opt-out token, of an AI company that <c>robots.txt</c> can address by its user agent.
/// </summary>
public sealed class AICrawler
{
    /// <summary>
    /// Gets or sets the user agent token written after <c>User-agent:</c>, such as <c>GPTBot</c>.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the company that runs the crawler, such as <c>OpenAI</c>.
    /// </summary>
    public string Owner { get; set; }

    /// <summary>
    /// Gets or sets what the crawler fetches pages for.
    /// </summary>
    public AICrawlerPurpose Purpose { get; set; }

    /// <summary>
    /// Gets or sets the URL of the owner's page about the crawler.
    /// </summary>
    public string DocumentationUrl { get; set; }
}

/// <summary>
/// What an AI crawler fetches pages for. The AI crawler settings set a policy per purpose.
/// </summary>
public enum AICrawlerPurpose
{
    /// <summary>
    /// Fetches pages to show and cite them in AI search answers.
    /// </summary>
    Search,

    /// <summary>
    /// Fetches a page because a person asked an assistant to read it.
    /// </summary>
    UserFetch,

    /// <summary>
    /// Collects pages to train AI models.
    /// </summary>
    Training,

    /// <summary>
    /// Not a crawler: a token a search engine's crawler honors to keep pages out of its AI models, such as
    /// <c>Google-Extended</c>.
    /// </summary>
    UseToken,
}

/// <summary>
/// The AI crawlers the AI crawler settings know. Add to <see cref="Crawlers"/> with
/// <c>services.Configure&lt;AICrawlerOptions&gt;(...)</c> when a new crawler appears; the module adds the crawlers it
/// knows first.
/// </summary>
public sealed class AICrawlerOptions
{
    /// <summary>
    /// Gets the known AI crawlers, by user agent.
    /// </summary>
    public IList<AICrawler> Crawlers { get; } = [];
}
