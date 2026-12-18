using CrestApps.OrchardCore.Seo.AICrawlers;

namespace CrestApps.OrchardCore.Seo.Models;

/// <summary>
/// The site settings that tell AI crawlers in <c>robots.txt</c> whether they may read the site. Nothing is written
/// until a policy is chosen.
/// </summary>
public sealed class AICrawlerSettings
{
    /// <summary>
    /// Gets or sets the policy of the crawlers that fetch pages to cite them in AI search answers.
    /// </summary>
    public AICrawlerPolicy SearchPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of the crawlers that fetch a page because a person asked an assistant to read it.
    /// </summary>
    public AICrawlerPolicy UserFetchPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of the crawlers that collect pages to train AI models.
    /// </summary>
    public AICrawlerPolicy TrainingPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of the tokens search engines honor to keep pages out of their AI models, such as
    /// <c>Google-Extended</c>.
    /// </summary>
    public AICrawlerPolicy UseTokenPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of single crawlers, by user agent, which replaces the policy of their purpose.
    /// </summary>
    public Dictionary<string, AICrawlerPolicy> Overrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the crawlers the site adds to the ones it knows, such as a new crawler not yet in the list. Each
    /// follows the policy of its purpose, or its own policy in <see cref="Overrides"/>.
    /// </summary>
    public List<AICrawler> CustomCrawlers { get; set; } = [];

    /// <summary>
    /// Gets or sets the paths the allowed AI crawlers may still not read, such as <c>/members</c>.
    /// </summary>
    public string[] DisallowedPaths { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether <c>robots.txt</c> carries a <c>Content-Signal</c> line that states the
    /// same choices as signals (<c>search</c>, <c>ai-input</c> and <c>ai-train</c>).
    /// </summary>
    public bool WriteContentSignals { get; set; }
}

/// <summary>
/// What <c>robots.txt</c> tells an AI crawler.
/// </summary>
public enum AICrawlerPolicy
{
    /// <summary>
    /// Writes nothing for the crawler: it follows the rules for every user agent.
    /// </summary>
    NoRule,

    /// <summary>
    /// Lets the crawler read the site, except the disallowed paths.
    /// </summary>
    Allow,

    /// <summary>
    /// Asks the crawler not to read the site.
    /// </summary>
    Disallow,
}
