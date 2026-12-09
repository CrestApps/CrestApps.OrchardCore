using CrestApps.OrchardCore.Bookings.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Mvc.Core.Utilities;

namespace CrestApps.OrchardCore.Bookings.Calendar;

/// <summary>
/// Puts every booking on the Bookings calendar, such as the bookings made before the Calendars feature was turned on.
/// </summary>
public sealed class BookingCalendarController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookingCalendarController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public BookingCalendarController(
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<BookingCalendarController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Adds or updates the calendar event of every booking.
    /// </summary>
    /// <returns>A redirect to the bookings calendar.</returns>
    [HttpPost]
    // Not under "bookings/", where BookingsAdminController's "bookings/{action}/{itemId?}" would take it as its Calendar action.
    [Admin("bookings-calendar/sync", "BookingsCalendarSync")]
    public async Task<IActionResult> Sync()
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        // The sync is only there while the Calendars feature is on.
        var sync = HttpContext.RequestServices.GetService<BookingCalendarSync>();

        if (sync is null)
        {
            return NotFound();
        }

        var changed = await sync.SyncAllAsync(HttpContext.RequestAborted);

        if (changed is null)
        {
            await _notifier.ErrorAsync(H["The Bookings calendar couldn't be created."]);

            return RedirectToCalendar();
        }

        await _notifier.SuccessAsync(H["{0} bookings were added to or updated on the Bookings calendar.", changed.Value]);

        return RedirectToCalendar();
    }

    private RedirectToActionResult RedirectToCalendar()
    {
        return RedirectToAction(nameof(BookingsAdminController.Calendar), typeof(BookingsAdminController).ControllerName(), new { area = BookingsConstants.Feature });
    }
}
