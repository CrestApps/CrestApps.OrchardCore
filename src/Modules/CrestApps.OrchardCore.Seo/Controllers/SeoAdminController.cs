using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Indexes;
using CrestApps.OrchardCore.Seo.Markdown;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Seo.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Seo.Controllers;

/// <summary>
/// Content › SEO: the overview of the site's scores, the audited pages and each page's report.
/// </summary>
public sealed class SeoAdminController : Controller
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly ISiteService _siteService;
    private readonly ISession _session;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoAdminController"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="session">The YesSql session.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SeoAdminController(
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IAuthorizationService authorizationService,
        ISiteService siteService,
        ISession session,
        INotifier notifier,
        IHtmlLocalizer<SeoAdminController> htmlLocalizer,
        IStringLocalizer<SeoAdminController> stringLocalizer)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _authorizationService = authorizationService;
        _siteService = siteService;
        _session = session;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    // The audit service is internal to the module, so it is resolved here rather than injected in the constructor.
    private SeoAuditService Audits => HttpContext.RequestServices.GetRequiredService<SeoAuditService>();

    /// <summary>
    /// Shows the site's average scores, its grades and the issues found on the most pages.
    /// </summary>
    /// <returns>The page.</returns>
    [Admin("seo", "SeoOverview")]
    public async Task<IActionResult> Overview()
    {
        if (!await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.ViewSeoReports))
        {
            return Forbid();
        }

        var summary = await Audits.GetSiteSummaryAsync(HttpContext.RequestAborted);

        var model = new SeoOverviewViewModel
        {
            AuditedPages = summary.AuditedPages,
            WaitingPages = summary.WaitingPages,
            LastAuditedUtc = summary.LastAuditedUtc,
            CanRunAudits = await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.RunSeoAudits),
            Lenses = GetLenses(lens => summary.Averages[lens]),
            Grades = summary.Grades,
            TopIssues = summary.Issues
                .Take(15)
                .Select(issue => new SeoIssueSummary(issue.CheckId, issue.Title, issue.Severity.ToString(), issue.Pages))
                .ToList(),
        };

        return View(model);
    }

    /// <summary>
    /// Lists the audited pages.
    /// </summary>
    /// <param name="q">The text searched for in the titles.</param>
    /// <param name="type">The content type.</param>
    /// <param name="grade">The grade.</param>
    /// <param name="issue">The id of a check the pages fail or meet in part.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The page.</returns>
    [Admin("seo/pages", "SeoPages")]
    public async Task<IActionResult> Pages(
        string q,
        string type,
        string grade,
        string issue,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.ViewSeoReports))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var query = _session.Query<SeoPageAudit, SeoPageAuditIndex>();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var search = q.Trim();
            query = query.Where(index => index.DisplayText.Contains(search));
        }

        if (!string.IsNullOrWhiteSpace(type))
        {
            query = query.Where(index => index.ContentType == type);
        }

        if (GetGradeRange(grade) is var (minimum, maximum))
        {
            query = query.Where(index => index.SeoScore >= minimum && index.SeoScore <= maximum);
        }

        IQuery<SeoPageAudit> filtered = query;

        if (!string.IsNullOrWhiteSpace(issue))
        {
            filtered = query.With<SeoPageAuditIssueIndex>(index => index.CheckId == issue);
        }

        var ordered = filtered.With<SeoPageAuditIndex>().OrderBy(index => index.SeoScore).ThenBy(index => index.DisplayText);
        var count = await ordered.CountAsync(HttpContext.RequestAborted);
        var audits = await ordered.Skip(pager.GetStartIndex()).Take(pager.PageSize).ListAsync(HttpContext.RequestAborted);

        var routeData = new RouteData();
        AddRouteValue(routeData, "q", q);
        AddRouteValue(routeData, "type", type);
        AddRouteValue(routeData, "grade", grade);
        AddRouteValue(routeData, "issue", issue);

        var auditedTypes = await Audits.GetAuditedTypesAsync();
        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(definition => auditedTypes.Contains(definition.Name))
            .OrderBy(definition => definition.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(definition => new SelectListItem(definition.DisplayName, definition.Name, definition.Name == type))
            .ToList();

        types.Insert(0, new SelectListItem(S["All types"], string.Empty, string.IsNullOrEmpty(type)));

        var grades = new List<SelectListItem> { new(S["All grades"], string.Empty, string.IsNullOrEmpty(grade)) };
        grades.AddRange(new[] { "A", "B", "C", "D", "F" }.Select(letter => new SelectListItem(S["Grade {0}", letter], letter, letter == grade)));

        return View(new SeoPagesViewModel
        {
            Search = q,
            ContentType = type,
            Grade = grade,
            Issue = issue,
            IssueTitle = string.IsNullOrEmpty(issue) ? null : Audits.GetAllChecks().FirstOrDefault(check => check.Id == issue)?.Title.Value ?? issue,
            ContentTypes = types,
            Grades = grades,
            CanRunAudits = await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.RunSeoAudits),
            List = new AdminListContext<SeoPageAudit>
            {
                Source = audits,
                Pager = (IShape)await shapeFactory.PagerAsync(pager, count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync<SeoPagesFiltersViewModel>("SeoPagesFilters", filters =>
                {
                    filters.FormId = "seo-pages-filter";
                    filters.ContentTypes = types;
                    filters.Grades = grades;
                }),
            },
        });
    }

    /// <summary>
    /// Shows a page's report: its lens scores and every check with how to fix it.
    /// </summary>
    /// <param name="contentItemId">The id of the content item.</param>
    /// <returns>The page.</returns>
    [Admin("seo/pages/{contentItemId}", "SeoPageReport")]
    public async Task<IActionResult> Report(string contentItemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.ViewSeoReports))
        {
            return Forbid();
        }

        var audit = await Audits.GetAsync(contentItemId);

        if (audit is null)
        {
            return NotFound();
        }

        return View(new SeoPageReportViewModel
        {
            Audit = audit,
            Lenses = GetLenses(audit.GetScore),
            CanRunAudits = await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.RunSeoAudits),
            MarkdownUrl = await GetMarkdownUrlAsync(contentItemId),
        });
    }

    /// <summary>
    /// Gets the URL of the Markdown version of a content item's page, from the published item rather than from the
    /// saved audit, whose URL may be older than the page's.
    /// </summary>
    private async Task<string> GetMarkdownUrlAsync(string contentItemId)
    {
        if (!(await _siteService.GetSettingsAsync<LlmsTxtSettings>()).MarkdownPagesEnabled)
        {
            return null;
        }

        var contentItem = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contentItem is null)
        {
            return null;
        }

        var visibility = await HttpContext.RequestServices.GetRequiredService<ISeoContentVisibility>().GetVisibilityAsync(contentItem);

        return visibility.IsVisible
            ? MarkdownPageUrls.ToMarkdownUrl(visibility.Url)
            : null;
    }

    /// <summary>
    /// Audits a content item's page now.
    /// </summary>
    /// <param name="contentItemId">The id of the content item.</param>
    /// <param name="returnUrl">The local URL to go back to.</param>
    /// <returns>A redirect to the page's report, or to the return URL.</returns>
    [HttpPost]
    [Admin("seo/pages/{contentItemId}/audit", "SeoPageAuditNow")]
    public async Task<IActionResult> AuditNow(string contentItemId, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.RunSeoAudits))
        {
            return Forbid();
        }

        var contentItem = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contentItem is null)
        {
            await _notifier.WarningAsync(H["Only published content items can be audited."]);
        }
        else
        {
            var audit = await Audits.AuditAsync(contentItem, HttpContext.RequestAborted);

            if (audit.Error is null && audit.StatusCode == 200)
            {
                await _notifier.SuccessAsync(H["'{0}' was audited: {1} for SEO.", contentItem.DisplayText, audit.Overall]);
            }
            else
            {
                await _notifier.WarningAsync(H["'{0}' could not be audited fully. See its report.", contentItem.DisplayText]);
            }
        }

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(Report), new { contentItemId });
    }

    /// <summary>
    /// Asks for every page to be audited again; the background task works through them.
    /// </summary>
    /// <returns>A redirect to the overview.</returns>
    [HttpPost]
    [Admin("seo/audit-all", "SeoAuditAll")]
    public async Task<IActionResult> AuditAll()
    {
        if (!await _authorizationService.AuthorizeAsync(User, AdvancedSeoPermissionsProvider.RunSeoAudits))
        {
            return Forbid();
        }

        var marked = 0;

        // The marked audits leave the query, so each batch is the first page of what is left.
        while (true)
        {
            var batch = (await _session.Query<SeoPageAudit, SeoPageAuditIndex>(index => !index.NeedsAudit)
                .OrderBy(index => index.Id)
                .Take(100)
                .ListAsync(HttpContext.RequestAborted))
                .ToList();

            if (batch.Count == 0)
            {
                break;
            }

            foreach (var audit in batch)
            {
                audit.NeedsAudit = true;
                await _session.SaveAsync(audit);
                marked++;
            }

            await _session.SaveChangesAsync(HttpContext.RequestAborted);
        }

        await _notifier.SuccessAsync(H.Plural(marked, "One page will be audited again in the next few minutes. Pages never audited are audited too.", "{0} pages will be audited again over the next minutes. Pages never audited are audited too."));

        return RedirectToAction(nameof(Overview));
    }

    private List<SeoLensSummary> GetLenses(Func<SeoLens, int?> score)
        => SeoScoring.Lenses.Select(lens =>
        {
            var value = score(lens);

            return lens switch
            {
                SeoLens.Seo => new SeoLensSummary(lens.ToString(), S["SEO"], S["Search engine optimization: ranking in search results."], value, SeoScoring.Grade(value)),
                SeoLens.Aeo => new SeoLensSummary(lens.ToString(), S["AEO"], S["Answer engine optimization: being the direct answer, such as a featured snippet or a voice answer."], value, SeoScoring.Grade(value)),
                SeoLens.Geo => new SeoLensSummary(lens.ToString(), S["GEO"], S["Generative engine optimization: being cited in AI answers, such as ChatGPT search or Perplexity."], value, SeoScoring.Grade(value)),
                SeoLens.Aio => new SeoLensSummary(lens.ToString(), S["AIO"], S["AI Overviews optimization: appearing in the AI summaries of search engines."], value, SeoScoring.Grade(value)),
                _ => new SeoLensSummary(lens.ToString(), S["LLMO"], S["Large language model optimization: being understood and described correctly by AI models."], value, SeoScoring.Grade(value)),
            };
        }).ToList();

    /// <summary>
    /// Gets the scores of a grade.
    /// </summary>
    /// <param name="grade">The grade letter.</param>
    /// <returns>The lowest and highest score, or <see langword="null"/>.</returns>
    internal static (int Minimum, int Maximum)? GetGradeRange(string grade)
        => grade switch
        {
            "A" => (90, 100),
            "B" => (75, 89),
            "C" => (60, 74),
            "D" => (40, 59),
            "F" => (0, 39),
            _ => null,
        };

    private static void AddRouteValue(RouteData routeData, string name, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            routeData.Values.TryAdd(name, value);
        }
    }
}
