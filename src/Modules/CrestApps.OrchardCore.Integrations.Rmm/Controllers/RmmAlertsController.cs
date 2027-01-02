using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.ViewModels;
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
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Integrations.Rmm.Controllers;

/// <summary>
/// Settings &gt; Integrations &gt; RMM Alerts: what the tools raised, and the tickets they opened.
/// </summary>
[Admin]
public sealed class RmmAlertsController : Controller
{
    private readonly RmmAlertStore _alerts;
    private readonly RmmConnectionStore _connections;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAlertsController"/> class.
    /// </summary>
    public RmmAlertsController(RmmAlertStore alerts, RmmConnectionStore connections, IAuthorizationService authorizationService, IStringLocalizer<RmmAlertsController> stringLocalizer)
    {
        _alerts = alerts;
        _connections = connections;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>Lists the alerts, the latest first.</summary>
    [Admin("integrations/rmm/alerts", "RmmAlertsIndex")]
    public async Task<IActionResult> Index(RmmAlertListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, RmmPermissions.ManageIntegrations))
        {
            return Forbid();
        }

        options ??= new RmmAlertListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (alerts, count) = await _alerts.PageAsync(options.ConnectionId, options.Status, pager.GetStartIndex(), pager.PageSize, options.Search, HttpContext.RequestAborted);
        var connections = await _connections.GetAllAsync(HttpContext.RequestAborted);

        options.Connections =
        [
            new SelectListItem(S["Any connection"], string.Empty, string.IsNullOrEmpty(options.ConnectionId)),
            .. connections.OrderBy(connection => connection.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(connection => new SelectListItem(connection.Name, connection.ItemId, connection.ItemId == options.ConnectionId)),
        ];
        options.Statuses =
        [
            new SelectListItem(S["Open or cleared"], string.Empty, options.Status is null),
            new SelectListItem(S["Open"], nameof(RmmAlertStatus.Open), options.Status == RmmAlertStatus.Open),
            new SelectListItem(S["Cleared"], nameof(RmmAlertStatus.Cleared), options.Status == RmmAlertStatus.Cleared),
        ];

        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(options.Search))
        {
            routeData.Values["Options.Search"] = options.Search;
        }

        if (!string.IsNullOrEmpty(options.ConnectionId))
        {
            routeData.Values["Options.ConnectionId"] = options.ConnectionId;
        }

        if (options.Status is { } status)
        {
            routeData.Values["Options.Status"] = status.ToString();
        }

        var filters = await shapeFactory.CreateAdminListFiltersAsync(
            "RmmAlerts",
            "rmm-alerts-form",
            new AdminListFilter("Options.ConnectionId", options.Connections, S["Filter by connection"], S["Connection"]),
            new AdminListFilter("Options.Status", options.Statuses, S["Filter by state"], S["State"]));

        return View(new RmmAlertListViewModel
        {
            Options = options,
            List = new AdminListContext<RmmAlert>
            {
                Source = alerts,
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
            },
        });
    }

    /// <summary>
    /// Keeps the filters in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("integrations/rmm/alerts", "RmmAlertsIndex")]
    public IActionResult IndexFilterPost(RmmAlertListOptions options)
        => RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            ["Options.Search"] = string.IsNullOrWhiteSpace(options?.Search) ? null : options.Search.Trim(),
            ["Options.ConnectionId"] = options?.ConnectionId,
            ["Options.Status"] = options?.Status?.ToString(),
        });
}
