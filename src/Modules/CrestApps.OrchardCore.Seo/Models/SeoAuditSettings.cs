using CrestApps.OrchardCore.Seo.Audits;

namespace CrestApps.OrchardCore.Seo.Models;

/// <summary>
/// When pages are audited, and the thresholds of the content checks.
/// </summary>
public sealed class SeoAuditSettings
{
    /// <summary>
    /// The fewest days between two scheduled audits of a page.
    /// </summary>
    public const int DefaultReauditDays = 7;

    /// <summary>
    /// Gets or sets a value indicating whether a page is audited soon after it is published.
    /// </summary>
    public bool AuditOnPublish { get; set; } = true;

    /// <summary>
    /// Gets or sets how many days an audit stays current.
    /// </summary>
    public int ReauditDays { get; set; } = DefaultReauditDays;

    /// <summary>
    /// Gets or sets the most pages the background task audits each time it runs, every five minutes.
    /// </summary>
    public int PagesPerRun { get; set; } = 20;

    /// <summary>
    /// Gets or sets the content types audited; empty audits every content type whose items have pages.
    /// </summary>
    public string[] ContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the ids of the checks turned off.
    /// </summary>
    public string[] DisabledChecks { get; set; } = [];

    /// <summary>
    /// Gets or sets the fewest words of a page.
    /// </summary>
    public int MinimumWords { get; set; } = 300;

    /// <summary>
    /// Gets or sets the fewest words of a cornerstone page.
    /// </summary>
    public int MinimumCornerstoneWords { get; set; } = 900;

    /// <summary>
    /// Gets or sets the most words of a section without a subheading.
    /// </summary>
    public int MaximumSectionWords { get; set; } = 300;

    /// <summary>
    /// Gets or sets the lowest Flesch Reading Ease of English text.
    /// </summary>
    public int MinimumReadingEase { get; set; } = 60;

    /// <summary>
    /// Gets the thresholds the checks use.
    /// </summary>
    /// <returns>The thresholds.</returns>
    public SeoAuditThresholds ToThresholds()
        => new()
        {
            MinimumWords = Math.Max(0, MinimumWords),
            MinimumCornerstoneWords = Math.Max(0, MinimumCornerstoneWords),
            MaximumSectionWords = Math.Max(50, MaximumSectionWords),
            MinimumReadingEase = Math.Clamp(MinimumReadingEase, 0, 100),
        };
}
