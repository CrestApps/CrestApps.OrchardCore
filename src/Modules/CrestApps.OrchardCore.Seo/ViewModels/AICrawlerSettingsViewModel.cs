using CrestApps.OrchardCore.Seo.AICrawlers;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Seo.ViewModels;

/// <summary>
/// The editor of the AI crawler settings.
/// </summary>
public class AICrawlerSettingsViewModel
{
    /// <summary>
    /// Gets or sets the preset applied on save, or <see cref="AICrawlerPreset.Custom"/> to keep the policies below.
    /// </summary>
    public AICrawlerPreset Preset { get; set; }

    /// <summary>
    /// Gets or sets the policy of the AI search crawlers.
    /// </summary>
    public AICrawlerPolicy SearchPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of the crawlers that fetch a page for a person.
    /// </summary>
    public AICrawlerPolicy UserFetchPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of the training crawlers.
    /// </summary>
    public AICrawlerPolicy TrainingPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of the AI use tokens.
    /// </summary>
    public AICrawlerPolicy UseTokenPolicy { get; set; }

    /// <summary>
    /// Gets or sets the policy of single crawlers, by user agent.
    /// </summary>
    public Dictionary<string, AICrawlerPolicy> Overrides { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether a <c>Content-Signal</c> line is written.
    /// </summary>
    public bool WriteContentSignals { get; set; }

    /// <summary>
    /// Gets or sets the known crawlers, with their purpose.
    /// </summary>
    [BindNever]
    public IList<AICrawlerViewModel> Crawlers { get; set; } = [];

    /// <summary>
    /// Gets or sets the crawlers the site added, keyed by a row key the editor makes up so rows can be added and
    /// removed in the page.
    /// </summary>
    public Dictionary<string, AICustomCrawlerViewModel> CustomCrawlers { get; set; } = [];

    /// <summary>
    /// Gets or sets the <c>robots.txt</c> the site serves now.
    /// </summary>
    [BindNever]
    public string RobotsPreview { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a physical <c>robots.txt</c> file replaces the generated one.
    /// </summary>
    [BindNever]
    public bool RobotsFileOverrides { get; set; }

    /// <summary>
    /// Gets or sets the AI crawlers that these settings write a group for and that another rule, such as Orchard
    /// Core's Additional rules, also names.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> ConflictingUserAgents { get; set; } = [];
}

/// <summary>
/// A known AI crawler in the editor.
/// </summary>
public class AICrawlerViewModel
{
    /// <summary>
    /// Gets or sets the user agent token.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the company that runs the crawler.
    /// </summary>
    public string Owner { get; set; }

    /// <summary>
    /// Gets or sets the localized purpose of the crawler.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets the URL of the owner's page about the crawler.
    /// </summary>
    public string DocumentationUrl { get; set; }

    /// <summary>
    /// Gets or sets the localized policy the crawler gets now.
    /// </summary>
    public string EffectivePolicy { get; set; }
}

/// <summary>
/// A crawler the site added, in the editor.
/// </summary>
public class AICustomCrawlerViewModel
{
    /// <summary>
    /// Gets or sets the user agent token.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the company that runs the crawler.
    /// </summary>
    public string Owner { get; set; }

    /// <summary>
    /// Gets or sets what the crawler fetches pages for.
    /// </summary>
    public AICrawlerPurpose Purpose { get; set; }

    /// <summary>
    /// Gets or sets the crawler's own policy; <see cref="AICrawlerPolicy.NoRule"/> follows its purpose.
    /// </summary>
    public AICrawlerPolicy Policy { get; set; }

    /// <summary>
    /// Gets or sets the localized policy the crawler gets now.
    /// </summary>
    public string EffectivePolicy { get; set; }
}

/// <summary>
/// The presets of the AI crawler settings.
/// </summary>
public enum AICrawlerPreset
{
    /// <summary>
    /// Keeps the policies as they are set.
    /// </summary>
    Custom,

    /// <summary>
    /// Allows AI search and assistants, and asks training crawlers not to read the site.
    /// </summary>
    AllowSearchBlockTraining,

    /// <summary>
    /// Allows every AI crawler.
    /// </summary>
    AllowAll,

    /// <summary>
    /// Asks every AI crawler not to read the site.
    /// </summary>
    BlockAll,

    /// <summary>
    /// Writes no AI crawler rules.
    /// </summary>
    NoRules,
}
