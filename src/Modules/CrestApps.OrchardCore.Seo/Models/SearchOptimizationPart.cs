using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.Models;

/// <summary>
/// What only an editor knows about a page's search optimization: the keyphrase it targets, the questions it answers,
/// whether it is a cornerstone page, and whether it is offered to AI agents and audited.
/// </summary>
public sealed class SearchOptimizationPart : ContentPart
{
    /// <summary>
    /// Gets or sets the phrase the page should be found for.
    /// </summary>
    public string FocusKeyphrase { get; set; }

    /// <summary>
    /// Gets or sets other phrases the page should be found for.
    /// </summary>
    public string[] RelatedKeyphrases { get; set; } = [];

    /// <summary>
    /// Gets or sets the questions the page answers, for answer engines.
    /// </summary>
    public string[] TargetQuestions { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the page is one of the site's most important pages, which the audit holds
    /// to stricter thresholds.
    /// </summary>
    public bool Cornerstone { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page is left out of <c>llms.txt</c>, its Markdown version and
    /// IndexNow.
    /// </summary>
    public bool ExcludeFromAI { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page is left out of the SEO audits.
    /// </summary>
    public bool ExcludeFromAudits { get; set; }
}
