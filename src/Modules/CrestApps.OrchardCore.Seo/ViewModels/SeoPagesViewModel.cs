using CrestApps.OrchardCore.Seo.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Seo.ViewModels;

/// <summary>
/// Content › SEO › Pages.
/// </summary>
public class SeoPagesViewModel
{
    /// <summary>
    /// Gets or sets the text searched for in the pages' titles.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the content type shown, or <see langword="null"/> for all.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets the grade shown, or <see langword="null"/> for all.
    /// </summary>
    public string Grade { get; set; }

    /// <summary>
    /// Gets or sets the check whose issue the pages have, or <see langword="null"/>.
    /// </summary>
    public string Issue { get; set; }

    /// <summary>
    /// Gets or sets the title of the check filtered by.
    /// </summary>
    public string IssueTitle { get; set; }

    /// <summary>
    /// Gets or sets the content types that can be chosen.
    /// </summary>
    public IList<SelectListItem> ContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the grades that can be chosen.
    /// </summary>
    public IList<SelectListItem> Grades { get; set; } = [];

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    public AdminListContext<SeoPageAudit> List { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may run audits.
    /// </summary>
    public bool CanRunAudits { get; set; }
}

/// <summary>
/// Content › SEO › Overview.
/// </summary>
public class SeoOverviewViewModel
{
    /// <summary>
    /// Gets or sets the number of audited pages.
    /// </summary>
    public int AuditedPages { get; set; }

    /// <summary>
    /// Gets or sets the number of pages waiting for an audit.
    /// </summary>
    public int WaitingPages { get; set; }

    /// <summary>
    /// Gets or sets the average score of each lens, in display order.
    /// </summary>
    public IList<SeoLensSummary> Lenses { get; set; } = [];

    /// <summary>
    /// Gets or sets the number of pages of each grade, A to F.
    /// </summary>
    public IList<(string Grade, int Pages)> Grades { get; set; } = [];

    /// <summary>
    /// Gets or sets the issues found on the most pages.
    /// </summary>
    public IList<SeoIssueSummary> TopIssues { get; set; } = [];

    /// <summary>
    /// Gets or sets when the last page was audited.
    /// </summary>
    public DateTime? LastAuditedUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user may run audits.
    /// </summary>
    public bool CanRunAudits { get; set; }
}

/// <summary>
/// The average score of a lens over the audited pages.
/// </summary>
/// <param name="Lens">The lens, such as <c>Seo</c>.</param>
/// <param name="Name">The name of the lens.</param>
/// <param name="Description">What the lens measures.</param>
/// <param name="Score">The average score.</param>
/// <param name="Grade">The grade of the average.</param>
public sealed record SeoLensSummary(string Lens, string Name, string Description, int? Score, string Grade);

/// <summary>
/// An issue and the number of pages that have it.
/// </summary>
/// <param name="CheckId">The id of the check.</param>
/// <param name="Title">The title of the check.</param>
/// <param name="Severity">The severity of the check.</param>
/// <param name="Pages">The number of pages that fail it or meet it in part.</param>
public sealed record SeoIssueSummary(string CheckId, string Title, string Severity, int Pages);

/// <summary>
/// Content › SEO › Pages › a page's report.
/// </summary>
public class SeoPageReportViewModel
{
    /// <summary>
    /// Gets or sets the audit.
    /// </summary>
    public SeoPageAudit Audit { get; set; }

    /// <summary>
    /// Gets or sets the lens names, by lens.
    /// </summary>
    public IList<SeoLensSummary> Lenses { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the user may run audits.
    /// </summary>
    public bool CanRunAudits { get; set; }

    /// <summary>
    /// Gets or sets the URL of the page's Markdown version, or <see langword="null"/> when Markdown pages are off.
    /// </summary>
    public string MarkdownUrl { get; set; }
}

/// <summary>
/// The filters at the end of the toolbar of Content › SEO › Pages.
/// </summary>
public class SeoPagesFiltersViewModel
{
    /// <summary>
    /// Gets or sets the id of the form the filters submit.
    /// </summary>
    public string FormId { get; set; }

    /// <summary>
    /// Gets or sets the content types that can be chosen.
    /// </summary>
    public IList<SelectListItem> ContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the grades that can be chosen.
    /// </summary>
    public IList<SelectListItem> Grades { get; set; } = [];
}

/// <summary>
/// The latest audit of a page, in its editor.
/// </summary>
public class SeoAuditSummaryViewModel
{
    /// <summary>
    /// Gets or sets the id of the content item.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the latest audit, or <see langword="null"/>.
    /// </summary>
    public SeoPageAudit Audit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the item has a published page to audit.
    /// </summary>
    public bool Published { get; set; }
}
