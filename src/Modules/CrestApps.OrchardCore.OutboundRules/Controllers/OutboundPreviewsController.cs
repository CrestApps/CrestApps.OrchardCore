using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.OutboundRules.Controllers;

/// <summary>
/// Says ahead of time which contacts of a campaign the rules would refuse, and when the others can first be reached.
/// </summary>
[Admin]
public sealed class OutboundPreviewsController : Controller
{
    private const string PagePath = "outbound-rules/preview/{source}/{id}";
    private const int RefreshSeconds = 5;

    private readonly OutboundPreviews _previews;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPreviewsController"/> class.
    /// </summary>
    /// <param name="previews">The checks.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundPreviewsController(
        OutboundPreviews previews,
        IAuthorizationService authorizationService,
        IStringLocalizer<OutboundPreviewsController> stringLocalizer)
    {
        _previews = previews;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the check of a campaign.
    /// </summary>
    /// <param name="source">The kind of campaign.</param>
    /// <param name="id">The id of the campaign.</param>
    /// <param name="options">Which contacts are listed.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="describer">Describes reasons.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin(PagePath, "OutboundPreview")]
    public async Task<IActionResult> Index(
        string source,
        string id,
        OutboundPreviewListOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IOutboundDecisionDescriber describer,
        [FromServices] IShapeFactory shapeFactory)
    {
        var (subject, problem) = await FindSubjectAsync(source, id);

        if (subject is null)
        {
            return problem;
        }

        options ??= new OutboundPreviewListOptions();

        var preview = await _previews.FindAsync(source, id, HttpContext.RequestAborted);

        if (preview?.State == OutboundPreviewState.Running)
        {
            Response.Headers["Refresh"] = RefreshSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var found = (preview?.Findings ?? [])
            .Where(finding => string.IsNullOrEmpty(options.Reason) || finding.ReasonCode == options.Reason)
            .ToArray();
        var pager = new Pager(pagerParameters, pagerOptions.Value);

        return View(new OutboundPreviewViewModel
        {
            Options = options,
            SourceKey = source,
            SubjectId = id,
            Subject = subject,
            Preview = preview,
            List = new AdminListContext<OutboundPreviewEntry>
            {
                Source = [.. found
                    .Skip(pager.GetStartIndex())
                    .Take(pager.PageSize)
                    .Select(finding => new OutboundPreviewEntry { SourceKey = source, SubjectId = id, Finding = finding })],
                Pager = await shapeFactory.PagerAsync(pager, found.Length, ToRouteValues(options)),
                ToolbarActions = await shapeFactory.CreateAsync<OutboundPreviewFiltersViewModel>("OutboundPreviewFilters", filters =>
                    filters.Reasons =
                    [
                        new SelectListItem(S["All reasons"], string.Empty, string.IsNullOrEmpty(options.Reason)),
                        .. (preview?.Findings ?? [])
                            .Select(finding => finding.ReasonCode)
                            .Distinct(StringComparer.Ordinal)
                            .Select(reason => new SelectListItem(describer.DescribeReason(reason), reason, reason == options.Reason))
                            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase),
                    ]),
            },
        });
    }

    /// <summary>
    /// Filters the contacts.
    /// </summary>
    /// <param name="source">The kind of campaign.</param>
    /// <param name="id">The id of the campaign.</param>
    /// <param name="model">The posted filters.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin(PagePath, "OutboundPreview")]
    public async Task<IActionResult> IndexFilterPost(string source, string id, OutboundPreviewViewModel model)
    {
        var (subject, problem) = await FindSubjectAsync(source, id);

        if (subject is null)
        {
            return problem;
        }

        var values = ToRouteValues(model.Options ?? new OutboundPreviewListOptions());
        values["source"] = source;
        values["id"] = id;

        return RedirectToAction(nameof(Index), values);
    }

    /// <summary>
    /// Checks a campaign.
    /// </summary>
    /// <param name="source">The kind of campaign.</param>
    /// <param name="id">The id of the campaign.</param>
    [HttpPost]
    [Admin(PagePath + "/start", "OutboundPreviewStart")]
    public async Task<IActionResult> Start(string source, string id)
    {
        var (subject, problem) = await FindSubjectAsync(source, id);

        if (subject is null)
        {
            return problem;
        }

        await _previews.StartAsync(source, id, HttpContext.RequestAborted);

        return RedirectToAction(nameof(Index), new { source, id });
    }

    /// <summary>
    /// Checks one contact of a campaign again, at this moment.
    /// </summary>
    /// <param name="source">The kind of campaign.</param>
    /// <param name="id">The id of the campaign.</param>
    /// <param name="position">The place of the contact in the check.</param>
    /// <param name="check">Checks a contact.</param>
    /// <param name="answers">Describes the answer.</param>
    [Admin(PagePath + "/{position:int}", "OutboundPreviewContact")]
    public async Task<IActionResult> Contact(
        string source,
        string id,
        int position,
        [FromServices] OutboundNumberCheck check,
        [FromServices] OutboundNumberAnswers answers)
    {
        var (subject, problem) = await FindSubjectAsync(source, id);

        if (subject is null)
        {
            return problem;
        }

        var preview = await _previews.FindAsync(source, id, HttpContext.RequestAborted);

        if (preview?.Findings.Find(item => item.Position == position) is not { } finding)
        {
            return NotFound();
        }

        return View(new OutboundPreviewContactViewModel
        {
            SourceKey = source,
            SubjectId = id,
            Subject = subject,
            Name = finding.Name,
            Request = finding.Request,
            Answer = await answers.CreateAsync(
                finding.Request.Destination,
                await check.CheckAsync(finding.Request, asIfEnforced: true, HttpContext.RequestAborted)),
        });
    }

    private async Task<(OutboundPreviewSubject Subject, IActionResult Problem)> FindSubjectAsync(string source, string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return (null, Forbid());
        }

        return await _previews.FindSubjectAsync(User, source, id, HttpContext.RequestAborted) is { } subject
            ? (subject, null)
            : (null, NotFound());
    }

    private static RouteValueDictionary ToRouteValues(OutboundPreviewListOptions options)
        => string.IsNullOrEmpty(options.Reason)
            ? []
            : new RouteValueDictionary { ["Options.Reason"] = options.Reason };
}
