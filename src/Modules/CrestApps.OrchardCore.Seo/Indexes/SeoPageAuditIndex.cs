using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Seo.Indexes;

/// <summary>
/// Finds and sorts page audits: one row per audited content item.
/// </summary>
public sealed class SeoPageAuditIndex : MapIndex
{
    /// <summary>
    /// The longest display text kept in the index.
    /// </summary>
    public const int DisplayTextLength = 255;

    /// <summary>
    /// Gets or sets the id of the content item.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the content type.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets the culture.
    /// </summary>
    public string Culture { get; set; }

    /// <summary>
    /// Gets or sets the display text, cut to <see cref="DisplayTextLength"/> characters.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets a hash of the title, to find pages with the same title.
    /// </summary>
    public string TitleHash { get; set; }

    /// <summary>
    /// Gets or sets a hash of the meta description, to find pages with the same description.
    /// </summary>
    public string DescriptionHash { get; set; }

    /// <summary>
    /// Gets or sets the SEO score, which is the overall score.
    /// </summary>
    public int? SeoScore { get; set; }

    /// <summary>
    /// Gets or sets the AEO score.
    /// </summary>
    public int? AeoScore { get; set; }

    /// <summary>
    /// Gets or sets the GEO score.
    /// </summary>
    public int? GeoScore { get; set; }

    /// <summary>
    /// Gets or sets the AIO score.
    /// </summary>
    public int? AioScore { get; set; }

    /// <summary>
    /// Gets or sets the LLMO score.
    /// </summary>
    public int? LlmoScore { get; set; }

    /// <summary>
    /// Gets or sets the number of failed checks.
    /// </summary>
    public int Failed { get; set; }

    /// <summary>
    /// Gets or sets the number of checks met in part.
    /// </summary>
    public int Warnings { get; set; }

    /// <summary>
    /// Gets or sets when the page was audited.
    /// </summary>
    public DateTime? AuditedUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page waits for an audit.
    /// </summary>
    public bool NeedsAudit { get; set; }
}

/// <summary>
/// One row per check a page did not pass, to list the issues of the site and the pages with an issue.
/// </summary>
public sealed class SeoPageAuditIssueIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the id of the content item.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the id of the check.
    /// </summary>
    public string CheckId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the check failed rather than being met in part.
    /// </summary>
    public bool Failed { get; set; }

    /// <summary>
    /// Gets or sets the severity of the check.
    /// </summary>
    public int Severity { get; set; }
}

/// <summary>
/// Maps page audits to their indexes.
/// </summary>
internal sealed class SeoPageAuditIndexProvider : IndexProvider<SeoPageAudit>
{
    /// <inheritdoc/>
    public override void Describe(DescribeContext<SeoPageAudit> context)
    {
        context
            .For<SeoPageAuditIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(audit => new SeoPageAuditIndex
            {
                ContentItemId = audit.ContentItemId,
                ContentType = audit.ContentType,
                Culture = audit.Culture,
                DisplayText = audit.DisplayText?.Length > SeoPageAuditIndex.DisplayTextLength ? audit.DisplayText[..SeoPageAuditIndex.DisplayTextLength] : audit.DisplayText,
                TitleHash = SeoAuditHashes.Of(audit.Title),
                DescriptionHash = SeoAuditHashes.Of(audit.MetaDescription),
                SeoScore = audit.GetScore(SeoLens.Seo),
                AeoScore = audit.GetScore(SeoLens.Aeo),
                GeoScore = audit.GetScore(SeoLens.Geo),
                AioScore = audit.GetScore(SeoLens.Aio),
                LlmoScore = audit.GetScore(SeoLens.Llmo),
                Failed = audit.Checks.Count(check => check.Status == SeoCheckStatus.Failed),
                Warnings = audit.Checks.Count(check => check.Status == SeoCheckStatus.Warning),
                AuditedUtc = audit.AuditedUtc,
                NeedsAudit = audit.NeedsAudit,
            });

        context
            .For<SeoPageAuditIssueIndex>()
            .ExclusiveToDocumentType()
            .Map(audit => audit.Checks
                .Where(check => check.Status is SeoCheckStatus.Failed or SeoCheckStatus.Warning)
                .Select(check => new SeoPageAuditIssueIndex
                {
                    ContentItemId = audit.ContentItemId,
                    CheckId = check.CheckId,
                    Failed = check.Status == SeoCheckStatus.Failed,
                    Severity = (int)check.Severity,
                }));
    }
}

/// <summary>
/// Hashes the titles and descriptions the index compares.
/// </summary>
internal static class SeoAuditHashes
{
    /// <summary>
    /// The length of a hash.
    /// </summary>
    public const int Length = 16;

    /// <summary>
    /// Hashes a text, ignoring case and surrounding spaces.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The hash, or <see langword="null"/> when the text is empty.</returns>
    public static string Of(string text)
        => string.IsNullOrWhiteSpace(text)
            ? null
            : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.Trim().ToLowerInvariant())))[..Length];
}
