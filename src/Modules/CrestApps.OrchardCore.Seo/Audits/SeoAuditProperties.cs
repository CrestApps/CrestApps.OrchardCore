namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// The keys of the values the audit adds to <see cref="SeoAuditContext.Properties"/> for the built-in checks.
/// </summary>
internal static class SeoAuditProperties
{
    /// <summary>
    /// The number of other audited pages with the same title (an <see cref="int"/>).
    /// </summary>
    public const string DuplicateTitles = "seo.duplicate-titles";

    /// <summary>
    /// The number of other audited pages with the same meta description (an <see cref="int"/>).
    /// </summary>
    public const string DuplicateDescriptions = "seo.duplicate-descriptions";

    /// <summary>
    /// Whether llms.txt lists the page (a <see cref="bool"/>), or absent when llms.txt is off.
    /// </summary>
    public const string ListedInLlmsTxt = "seo.llms-txt-listed";

    /// <summary>
    /// Whether Markdown versions of pages are served (a <see cref="bool"/>).
    /// </summary>
    public const string MarkdownPagesEnabled = "seo.markdown-pages";

    /// <summary>
    /// The AI crawler settings (an <see cref="Models.AICrawlerSettings"/>).
    /// </summary>
    public const string AICrawlerSettings = "seo.ai-crawlers";
}
