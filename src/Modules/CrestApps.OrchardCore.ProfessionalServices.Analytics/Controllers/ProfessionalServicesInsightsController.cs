using System.Security.Claims;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;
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

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Controllers;

/// <summary>
/// The insight cards: the list of the cards a person may see, and dismissing a card, marking it handled or opening it
/// again. The cards are shared, so everyone sees what was decided: that needs
/// <see cref="ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights"/> and seeing every reason of the card.
/// </summary>
[Admin]
public sealed class ProfessionalServicesInsightsController : Controller
{
    private readonly ProfessionalServicesInsightService _insights;
    private readonly ProfessionalServicesInsightAccess _access;
    private readonly ProfessionalServicesInsightText _text;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public ProfessionalServicesInsightsController(
        ProfessionalServicesInsightService insights,
        ProfessionalServicesInsightAccess access,
        ProfessionalServicesInsightText text,
        INotifier notifier,
        IHtmlLocalizer<ProfessionalServicesInsightsController> htmlLocalizer,
        IStringLocalizer<ProfessionalServicesInsightsController> stringLocalizer)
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
    [Admin("professional-services/insights", "ProfessionalServicesInsightsIndex")]
    public async Task<IActionResult> Index(ProfessionalServicesInsightListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _access.CanViewAsync(User))
        {
            return Forbid();
        }

        options ??= new ProfessionalServicesInsightListOptions();

        ProfessionalServicesInsightStatus? status = string.Equals(options.Status, ProfessionalServicesInsightListOptions.AnyStatus, StringComparison.Ordinal)
            ? null
            : Enum.TryParse<ProfessionalServicesInsightStatus>(options.Status, out var chosen) ? chosen : ProfessionalServicesInsightStatus.Open;
        ProfessionalServicesInsightKind? kind = Enum.TryParse<ProfessionalServicesInsightKind>(options.Kind, out var chosenKind) ? chosenKind : null;

        var visible = await _access.FilterAsync(User, await _insights.GetLatestAsync(status, kind, HttpContext.RequestAborted), HttpContext.RequestAborted);
        var pager = new Pager(pagerParameters, pagerOptions.Value);

        options.Statuses =
        [
            .. Enum.GetValues<ProfessionalServicesInsightStatus>().Select(value => new SelectListItem(_text.Status(value), value.ToString(), status == value)),
            new SelectListItem(S["Any state"], ProfessionalServicesInsightListOptions.AnyStatus, status is null),
        ];
        options.Kinds =
        [
            new SelectListItem(S["Any kind"], string.Empty, kind is null),
            .. Enum.GetValues<ProfessionalServicesInsightKind>().Select(value => new SelectListItem(_text.Kind(value), value.ToString(), kind == value)),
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

        return View(new ProfessionalServicesInsightListViewModel
        {
            CanManage = await _access.CanManageAsync(User),
            Options = options,
            List = new AdminListContext<ProfessionalServicesInsight>
            {
                Source = [.. visible.Skip(pager.GetStartIndex()).Take(pager.PageSize)],
                ToolbarActions = await shapeFactory.CreateAdminListFiltersAsync(
                    "ProfessionalServicesInsights",
                    "professional-services-insights-form",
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
    [Admin("professional-services/insights", "ProfessionalServicesInsightsIndex")]
    public IActionResult IndexFilterPost(ProfessionalServicesInsightListOptions options)
        => RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            ["Options.Status"] = options?.Status,
            ["Options.Kind"] = options?.Kind,
        });

    /// <summary>
    /// Dismisses a card: it needs nothing. It stays dismissed while its signal is the same.
    /// </summary>
    [HttpPost]
    [Admin("professional-services/insights/{id}/dismiss", "ProfessionalServicesInsightsDismiss")]
    public Task<IActionResult> Dismiss(string id, string returnUrl)
        => SetStatusAsync(id, ProfessionalServicesInsightStatus.Dismissed, returnUrl, H["The insight was dismissed."]);

    /// <summary>
    /// Marks a card handled. It stays handled while its signal is the same.
    /// </summary>
    [HttpPost]
    [Admin("professional-services/insights/{id}/handle", "ProfessionalServicesInsightsHandle")]
    public Task<IActionResult> Handle(string id, string returnUrl)
        => SetStatusAsync(id, ProfessionalServicesInsightStatus.Handled, returnUrl, H["The insight was marked handled."]);

    /// <summary>
    /// Opens a dismissed or handled card again.
    /// </summary>
    [HttpPost]
    [Admin("professional-services/insights/{id}/reopen", "ProfessionalServicesInsightsReopen")]
    public Task<IActionResult> Reopen(string id, string returnUrl)
        => SetStatusAsync(id, ProfessionalServicesInsightStatus.Open, returnUrl, H["The insight is open again."]);

    private async Task<IActionResult> SetStatusAsync(string id, ProfessionalServicesInsightStatus status, string returnUrl, LocalizedHtmlString done)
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
