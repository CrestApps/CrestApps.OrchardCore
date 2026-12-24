using CrestApps.OrchardCore.Seo.Audits;

namespace CrestApps.OrchardCore.Seo.Models;

/// <summary>
/// The latest audit of a content item's page, with every check's result and a short score history.
/// </summary>
public sealed class SeoPageAudit
{
    /// <summary>
    /// Gets or sets the document id.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the id of the content item.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the content type of the item.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets the culture of the item, or <see langword="null"/>.
    /// </summary>
    public string Culture { get; set; }

    /// <summary>
    /// Gets or sets the display text of the item.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets the URL that was audited.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the page's title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the page's meta description.
    /// </summary>
    public string MetaDescription { get; set; }

    /// <summary>
    /// Gets or sets when the page was audited, or <see langword="null"/> when it waits for its first audit.
    /// </summary>
    public DateTime? AuditedUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page changed and waits for an audit.
    /// </summary>
    public bool NeedsAudit { get; set; }

    /// <summary>
    /// Gets or sets the HTTP status code of the page.
    /// </summary>
    public int StatusCode { get; set; }

    /// <summary>
    /// Gets or sets why the page could not be audited, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the scores by lens: <c>Seo</c>, <c>Aeo</c>, <c>Geo</c>, <c>Aio</c> and <c>Llmo</c>.
    /// </summary>
    public Dictionary<string, int?> Scores { get; set; } = [];

    /// <summary>
    /// Gets or sets the number of words of the main text.
    /// </summary>
    public int Words { get; set; }

    /// <summary>
    /// Gets or sets the Flesch Reading Ease of the text, or <see langword="null"/>.
    /// </summary>
    public double? ReadingEase { get; set; }

    /// <summary>
    /// Gets or sets how long the page took to answer, in milliseconds.
    /// </summary>
    public long ResponseMilliseconds { get; set; }

    /// <summary>
    /// Gets or sets an id of the set of checks the audit ran, so a change of rules shows in the history.
    /// </summary>
    public string CheckSetVersion { get; set; }

    /// <summary>
    /// Gets or sets the results of the checks.
    /// </summary>
    public List<SeoPageAuditCheck> Checks { get; set; } = [];

    /// <summary>
    /// Gets or sets the score of each day the page was audited, oldest first.
    /// </summary>
    public List<SeoScorePoint> History { get; set; } = [];

    /// <summary>
    /// Gets the score of a lens.
    /// </summary>
    /// <param name="lens">The lens.</param>
    /// <returns>The score, or <see langword="null"/>.</returns>
    public int? GetScore(SeoLens lens)
        => Scores.TryGetValue(lens.ToString(), out var score) ? score : null;

    /// <summary>
    /// Gets the overall score, which is the SEO lens.
    /// </summary>
    public int? Overall => GetScore(SeoLens.Seo);
}

/// <summary>
/// The saved result of one check.
/// </summary>
public sealed class SeoPageAuditCheck
{
    /// <summary>
    /// Gets or sets the id of the check.
    /// </summary>
    public string CheckId { get; set; }

    /// <summary>
    /// Gets or sets the title of the check, in the language of the audit.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the group of the check.
    /// </summary>
    public SeoCheckCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the lenses of the check.
    /// </summary>
    public SeoLens Lenses { get; set; }

    /// <summary>
    /// Gets or sets the severity of the check.
    /// </summary>
    public SeoCheckSeverity Severity { get; set; }

    /// <summary>
    /// Gets or sets the outcome.
    /// </summary>
    public SeoCheckStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the credit earned, from 0 to 1.
    /// </summary>
    public double Score { get; set; }

    /// <summary>
    /// Gets or sets what was found.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets how to fix it.
    /// </summary>
    public string Recommendation { get; set; }

    /// <summary>
    /// Gets or sets the values found.
    /// </summary>
    public List<string> Evidence { get; set; } = [];

    /// <summary>
    /// Gets or sets the standard the check comes from.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the URL of the standard.
    /// </summary>
    public string SourceUrl { get; set; }
}

/// <summary>
/// The scores of a page on a day.
/// </summary>
public sealed class SeoScorePoint
{
    /// <summary>
    /// Gets or sets when the page was audited.
    /// </summary>
    public DateTime AuditedUtc { get; set; }

    /// <summary>
    /// Gets or sets the scores by lens.
    /// </summary>
    public Dictionary<string, int?> Scores { get; set; } = [];

    /// <summary>
    /// Gets or sets the set of checks the audit ran.
    /// </summary>
    public string CheckSetVersion { get; set; }
}
