namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// The audits of the site summed up.
/// </summary>
internal sealed class SeoSiteSummary
{
    /// <summary>
    /// Gets the number of pages audited.
    /// </summary>
    public int AuditedPages { get; init; }

    /// <summary>
    /// Gets the number of pages waiting for an audit.
    /// </summary>
    public int WaitingPages { get; init; }

    /// <summary>
    /// Gets when the latest audit ran, in UTC.
    /// </summary>
    public DateTime? LastAuditedUtc { get; init; }

    /// <summary>
    /// Gets the average score of each lens, or <see langword="null"/> when no page has one.
    /// </summary>
    public IReadOnlyDictionary<SeoLens, int?> Averages { get; init; }

    /// <summary>
    /// Gets the number of pages in each SEO grade, best first.
    /// </summary>
    public IList<(string Grade, int Pages)> Grades { get; init; }

    /// <summary>
    /// Gets the checks pages fail or meet in part, the most serious and widespread first.
    /// </summary>
    public IReadOnlyList<SeoIssueCount> Issues { get; init; }
}

/// <summary>
/// A check that pages fail or meet in part, and on how many pages.
/// </summary>
/// <param name="CheckId">The id of the check.</param>
/// <param name="Title">The title of the check.</param>
/// <param name="Severity">The severity of the check.</param>
/// <param name="Lenses">The lenses the check counts for.</param>
/// <param name="Pages">The number of pages.</param>
internal sealed record SeoIssueCount(string CheckId, string Title, SeoCheckSeverity Severity, SeoLens Lenses, int Pages);
