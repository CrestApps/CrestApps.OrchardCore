using System.Security.Claims;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.Consent.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Consent.Controllers;

/// <summary>
/// The messages that may be a request to stop, for somebody to read and decide.
/// </summary>
[Admin]
[Feature(ConsentConstants.Features.Grants)]
public sealed class StopRequestsController : Controller
{
    private readonly IStopRequestService _requests;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StopRequestsController"/> class.
    /// </summary>
    /// <param name="requests">The possible stops.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StopRequestsController(
        IStopRequestService requests,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<StopRequestsController> htmlLocalizer,
        IStringLocalizer<StopRequestsController> stringLocalizer)
    {
        _requests = requests;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the messages.
    /// </summary>
    /// <param name="state">Which messages to list.</param>
    /// <param name="pagerParameters">The pager's parameters.</param>
    /// <param name="pagerOptions">The pager's options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The page.</returns>
    [Admin("possible-stops", "StopRequestsIndex")]
    public async Task<IActionResult> Index(
        StopRequestState state,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ViewConsentGrants))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (requests, count) = await _requests.ListAsync(state, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (state != StopRequestState.Open)
        {
            routeData.Values.TryAdd(nameof(state), state);
        }

        return View(new StopRequestsIndexViewModel
        {
            State = state,
            List = new AdminListContext<StopRequest>
            {
                Source = requests,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync<StopRequestsFiltersViewModel>("StopRequestsFilters", filters => filters.States =
                [
                    new SelectListItem(S["Waiting to be read"], nameof(StopRequestState.Open), state == StopRequestState.Open),
                    new SelectListItem(S["Was a stop"], nameof(StopRequestState.Stop), state == StopRequestState.Stop),
                    new SelectListItem(S["Was not a stop"], nameof(StopRequestState.NotAStop), state == StopRequestState.NotAStop),
                ]),
            },
        });
    }

    /// <summary>
    /// Records what the user decided about a message.
    /// </summary>
    /// <param name="id">The message's id.</param>
    /// <param name="isStop">Whether it was a request to stop.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("possible-stops/{id}/decide", "StopRequestsDecide")]
    public async Task<IActionResult> Decide(string id, bool isStop)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ManageConsentGrants))
        {
            return Forbid();
        }

        if (!await _requests.DecideAsync(id, isStop, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted))
        {
            await _notifier.WarningAsync(H["This message was decided already."]);
        }
        else if (isStop)
        {
            await _notifier.SuccessAsync(H["The stop has been recorded. This person isn't contacted that way any more."]);
        }
        else
        {
            await _notifier.SuccessAsync(H["Noted. Automated calls and texts to this person may go on."]);
        }

        return RedirectToAction(nameof(Index));
    }
}
