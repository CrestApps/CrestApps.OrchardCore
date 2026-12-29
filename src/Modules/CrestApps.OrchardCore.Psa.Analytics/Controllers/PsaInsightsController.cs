using System.Security.Claims;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Psa.Analytics.Insights;
using CrestApps.OrchardCore.Psa.Analytics.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.Psa.Analytics.Controllers;

/// <summary>
/// The insight cards: the list of the cards a person may see, and dismissing a card, marking it handled or opening it
/// again. The cards are shared, so everyone sees what was decided: that needs
/// <see cref="PsaAnalyticsPermissions.ManagePsaInsights"/> and seeing every reason of the card.
/// </summary>
[Admin]
public sealed class PsaInsightsController : Controller
{
    private readonly PsaInsightService _insights;
    private readonly PsaInsightAccess _access;
    private readonly PsaInsightText _text;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public PsaInsightsController(
        PsaInsightService insights,
        PsaInsightAccess access,
        PsaInsightText text,
        INotifier notifier,
        IHtmlLocalizer<PsaInsightsController> htmlLocalizer,
        IStringLocalizer<PsaInsightsController> stringLocalizer)
    {
        _insights = insights;
        _access = access;
        _text = text;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the cards the person may see: the open ones, or those in the state the filter picks.
    /// </summary>
    [Admin("psa/insights", "PsaInsightsIndex")]
    public async Task<IActionResult> Index(PsaInsightListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _access.CanViewAsync(User))
        {
            return Forbid();
        }

        options ??= new PsaInsightListOptions();

        PsaInsightStatus? status = string.Equals(options.Status, PsaInsightListOptions.AnyStatus, StringComparison.Ordinal)
            ? null
            : Enum.TryParse<PsaInsightStatus>(options.Status, out var chosen) ? chosen : PsaInsightStatus.Open;
        PsaInsightKind? kind = Enum.TryParse<PsaInsightKind>(options.Kind, out var chosenKind) ? chosenKind : null;

        var visible = await _access.FilterAsync(User, await _insights.ListAsync(status, kind, HttpContext.RequestAborted), HttpContext.RequestAborted);
        var pager = new Pager(pagerParameters, pagerOptions.Value);

        options.Statuses =
        [
            .. Enum.GetValues<PsaInsightStatus>().Select(value => new SelectListItem(_text.Status(value), value.ToString(), status == value)),
            new SelectListItem(S["Any state"], PsaInsightListOptions.AnyStatus, status is null),
        ];
        options.Kinds =
        [
            new SelectListItem(S["Any kind"], string.Empty, kind is null),
            .. Enum.GetValues<PsaInsightKind>().Select(value => new SelectListItem(_text.Kind(value), value.ToString(), kind == value)),
        ];

        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(options.Status))
        {
            routeData.Values["Options.Status"] = options.Status;
        }

        if (kind is not null)
        {
            routeData.Values["Options.Kind"] = options.Kind;
        }

        return View(new PsaInsightListViewModel
        {
            CanManage = await _access.CanManageAsync(User),
            Options = options,
            List = new AdminListContext<PsaInsight>
            {
                Source = [.. visible.Skip(pager.GetStartIndex()).Take(pager.PageSize)],
                ToolbarActions = await shapeFactory.CreateAdminListFiltersAsync(
                    "PsaInsights",
                    "psa-insights-form",
                    new AdminListFilter("Options.Status", options.Statuses, S["Filter by state"], S["State"]),
                    new AdminListFilter("Options.Kind", options.Kinds, S["Filter by kind"], S["Kind"])),
                Pager = await shapeFactory.PagerAsync(pager, visible.Count, routeData),
            },
        });
    }

    /// <summary>
    /// Keeps the filters in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("psa/insights", "PsaInsightsIndex")]
    public IActionResult IndexFilterPost(PsaInsightListOptions options)
        => RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            ["Options.Status"] = options?.Status,
            ["Options.Kind"] = options?.Kind,
        });

    /// <summary>
    /// Dismisses a card: it needs nothing. It stays dismissed while its signal is the same.
    /// </summary>
    [HttpPost]
    [Admin("psa/insights/{id}/dismiss", "PsaInsightsDismiss")]
    public Task<IActionResult> Dismiss(string id, string returnUrl)
        => SetStatusAsync(id, PsaInsightStatus.Dismissed, returnUrl, H["The insight was dismissed."]);

    /// <summary>
    /// Marks a card handled. It stays handled while its signal is the same.
    /// </summary>
    [HttpPost]
    [Admin("psa/insights/{id}/handle", "PsaInsightsHandle")]
    public Task<IActionResult> Handle(string id, string returnUrl)
        => SetStatusAsync(id, PsaInsightStatus.Handled, returnUrl, H["The insight was marked handled."]);

    /// <summary>
    /// Opens a dismissed or handled card again.
    /// </summary>
    [HttpPost]
    [Admin("psa/insights/{id}/reopen", "PsaInsightsReopen")]
    public Task<IActionResult> Reopen(string id, string returnUrl)
        => SetStatusAsync(id, PsaInsightStatus.Open, returnUrl, H["The insight is open again."]);

    private async Task<IActionResult> SetStatusAsync(string id, PsaInsightStatus status, string returnUrl, LocalizedHtmlString done)
    {
        if (await _insights.FindAsync(id, HttpContext.RequestAborted) is not { } insight)
        {
            return NotFound();
        }

        if (!await _access.CanManageAsync(User, insight, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        if (await _insights.SetStatusAsync(insight, status, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(done);
        }
        else
        {
            await _notifier.WarningAsync(H["The insight was already in that state, or its signal has cleared."]);
        }

        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }
}
