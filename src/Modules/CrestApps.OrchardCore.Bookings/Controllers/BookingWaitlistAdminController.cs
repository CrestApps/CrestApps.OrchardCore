using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Bookings.Controllers;

/// <summary>
/// Commerce › Booking Waitlist: the people waiting for places on full departure dates and those offered places, with
/// taking someone off the list.
/// </summary>
[Admin("booking-waitlist/{action}/{itemId?}", "BookingWaitlist{action}")]
public sealed class BookingWaitlistAdminController : Controller
{
    private readonly IBookingWaitlistStore _entries;
    private readonly BookingWaitlistService _waitlist;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public BookingWaitlistAdminController(
        IBookingWaitlistStore entries,
        BookingWaitlistService waitlist,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IShapeFactory shapeFactory,
        IHtmlLocalizer<BookingWaitlistAdminController> htmlLocalizer,
        IStringLocalizer<BookingWaitlistAdminController> stringLocalizer)
    {
        _entries = entries;
        _waitlist = waitlist;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("booking-waitlist", "BookingWaitlist")]
    public async Task<IActionResult> Index(string q, BookingWaitlistStatus? status, string contentItemId, string date, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var query = new BookingWaitlistQuery { Search = q, Status = status, ContentItemId = contentItemId, SlotKey = date };
        var (count, entries) = await _entries.PageAsync(query, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        if (status is not null)
        {
            routeData.Values.TryAdd("status", status.ToString());
        }

        if (!string.IsNullOrEmpty(contentItemId))
        {
            routeData.Values.TryAdd("contentItemId", contentItemId);
        }

        if (!string.IsNullOrEmpty(date))
        {
            routeData.Values.TryAdd("date", date);
        }

        var model = new BookingWaitlistIndexViewModel
        {
            Search = q,
            Status = status,
            ContentItemId = contentItemId,
            Date = date,
            ProductTitle = string.IsNullOrEmpty(contentItemId) ? null : (await _contentManager.GetAsync(contentItemId, VersionOptions.Latest))?.DisplayText,
            List = new AdminListContext<BookingWaitlistEntry>
            {
                Source = entries,
                Pager = (IShape)await _shapeFactory.PagerAsync(pager, count, routeData),
            },
        };

        // The filters render at the end of the list's toolbar.
        model.List.ToolbarActions = await _shapeFactory.CreateAsync("BookingWaitlistAdminListFilters", Arguments.From(new
        {
            Statuses = new List<SelectListItem>
            {
                new(S["Waiting or offered"], string.Empty, status is null),
                new(S["Waiting"], nameof(BookingWaitlistStatus.Waiting), status == BookingWaitlistStatus.Waiting),
                new(S["Offered"], nameof(BookingWaitlistStatus.Offered), status == BookingWaitlistStatus.Offered),
                new(S["Booked"], nameof(BookingWaitlistStatus.Booked), status == BookingWaitlistStatus.Booked),
                new(S["Expired"], nameof(BookingWaitlistStatus.Expired), status == BookingWaitlistStatus.Expired),
                new(S["Removed"], nameof(BookingWaitlistStatus.Removed), status == BookingWaitlistStatus.Removed),
            },
        }));

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Remove(string itemId, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await _entries.FindByIdAsync(itemId, HttpContext.RequestAborted) is not { } entry)
        {
            return NotFound();
        }

        var offered = entry.Status == BookingWaitlistStatus.Offered;

        if (await _waitlist.RemoveAsync(entry, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(offered
                ? H["{0} was taken off the waitlist, and the places offered to them passed on.", entry.CustomerName ?? entry.CustomerEmail]
                : H["{0} was taken off the waitlist.", entry.CustomerName ?? entry.CustomerEmail]);
        }
        else
        {
            await _notifier.WarningAsync(H["Only someone waiting or offered places can be taken off the waitlist."]);
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }
}
