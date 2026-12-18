namespace CrestApps.OrchardCore.Seo.ViewModels;

/// <summary>
/// The editor of the Search Optimization part.
/// </summary>
public class SearchOptimizationPartViewModel
{
    /// <summary>
    /// Gets or sets the phrase the page should be found for.
    /// </summary>
    public string FocusKeyphrase { get; set; }

    /// <summary>
    /// Gets or sets other phrases the page should be found for, one per line.
    /// </summary>
    public string RelatedKeyphrases { get; set; }

    /// <summary>
    /// Gets or sets the questions the page answers, one per line.
    /// </summary>
    public string TargetQuestions { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page is a cornerstone page.
    /// </summary>
    public bool Cornerstone { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page is left out of what is offered to AI agents.
    /// </summary>
    public bool ExcludeFromAI { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page is left out of the SEO audits.
    /// </summary>
    public bool ExcludeFromAudits { get; set; }
}
