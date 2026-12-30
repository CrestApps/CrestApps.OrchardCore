using System.Globalization;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Bookings.Controllers;

/// <summary>
/// Commerce › Bookings: what's booked, each booking's page with what can be done to it, a product's dates, and a
/// calendar.
/// </summary>
[Admin("bookings/{action}/{itemId?}", "Bookings{action}")]
public sealed class BookingsAdminController : Controller
{
    private readonly IBookingStore _bookings;
    private readonly IBookingSlotStore _slots;
    private readonly IBookingBalanceStore _balances;
    private readonly BookingService _service;
    private readonly BookingCapacityService _capacity;
    private readonly BookingBalanceCharger _charger;
    private readonly BookingDates _dates;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;
    private readonly IClock _clock;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public BookingsAdminController(
        IBookingStore bookings,
        IBookingSlotStore slots,
        IBookingBalanceStore balances,
        BookingService service,
        BookingCapacityService capacity,
        BookingBalanceCharger charger,
        BookingDates dates,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IShapeFactory shapeFactory,
        IClock clock,
        IHtmlLocalizer<BookingsAdminController> htmlLocalizer,
        IStringLocalizer<BookingsAdminController> stringLocalizer)
    {
        _bookings = bookings;
        _slots = slots;
        _balances = balances;
        _service = service;
        _capacity = capacity;
        _charger = charger;
        _dates = dates;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        _clock = clock;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("bookings", "Bookings")]
    public async Task<IActionResult> Index(string q, BookingStatus? status, string when, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        var upcoming = !string.Equals(when, "all", StringComparison.Ordinal);
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, bookings) = await _bookings.PageAsync(new BookingQuery { Search = q, Status = status, Upcoming = upcoming }, _clock.UtcNow, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        if (status is not null)
        {
            routeData.Values.TryAdd("status", status.ToString());
        }

        if (!upcoming)
        {
            routeData.Values.TryAdd("when", "all");
        }

        var model = new BookingsIndexViewModel
        {
            Search = q,
            Status = status,
            Upcoming = upcoming,
            List = new AdminListContext<Booking>
            {
                Source = bookings,
                Pager = (IShape)await _shapeFactory.PagerAsync(pager, count, routeData),
            },
        };

        // The filters render at the end of the list's toolbar.
        model.List.ToolbarActions = await _shapeFactory.CreateAsync("BookingsAdminListFilters", Arguments.From(new
        {
            Statuses = new List<SelectListItem>
            {
                new(S["Every booking"], string.Empty, status is null),
                new(S["Requested"], nameof(BookingStatus.Requested), status == BookingStatus.Requested),
                new(S["Confirmed"], nameof(BookingStatus.Confirmed), status == BookingStatus.Confirmed),
                new(S["Completed"], nameof(BookingStatus.Completed), status == BookingStatus.Completed),
                new(S["No-shows"], nameof(BookingStatus.NoShow), status == BookingStatus.NoShow),
                new(S["Canceled"], nameof(BookingStatus.Canceled), status == BookingStatus.Canceled),
            },
            Whens = new List<SelectListItem>
            {
                new(S["From today"], string.Empty, upcoming),
                new(S["Any date"], "all", !upcoming),
            },
        }));

        return View(model);
    }

    public async Task<IActionResult> Detail(string itemId, [FromServices] IContentItemDisplayManager displayManager, [FromServices] IUpdateModelAccessor updateModelAccessor, [FromServices] CrestApps.OrchardCore.Orders.Core.Services.IOrderStore orders)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await _bookings.FindByIdAsync(itemId) is not { } booking)
        {
            return NotFound();
        }

        // A request is booked before its buyer is named on the order; the order says who they are.
        if (string.IsNullOrEmpty(booking.CustomerEmail) && await orders.FindByIdAsync(booking.OrderId, HttpContext.RequestAborted) is { } order)
        {
            booking.CustomerName ??= order.CustomerName;
            booking.CustomerEmail = order.CustomerEmail;
        }

        var model = new BookingDetailViewModel
        {
            Booking = booking,
            Balance = await _balances.FindByOrderAsync(booking.OrderId, HttpContext.RequestAborted),
            Cancellation = booking.Status is BookingStatus.Confirmed or BookingStatus.Requested or BookingStatus.Held
                ? await _service.QuoteCancellationAsync(booking, HttpContext.RequestAborted)
                : null,
            IsBalanceBeingPaid = await _service.IsBalanceBeingPaidAsync(booking, HttpContext.RequestAborted),
            TimeZone = await _capacity.GetTimeZoneAsync(),
            OrderUrl = Url.RouteUrl("OrdersDetail", new { orderId = booking.OrderId }),
        };

        // A time of a series shows the others, and can cancel the rest of the series with it.
        if (!string.IsNullOrEmpty(booking.SeriesId))
        {
            model.Series = [.. await _service.ListSeriesAsync(booking, HttpContext.RequestAborted)];
            model.RestOfSeries = [.. await _service.ListRestOfSeriesAsync(booking, HttpContext.RequestAborted)];

            // Only from a time that is still booked: the rest of the series is that time and the later ones.
            if (model.Cancellation is not null && model.RestOfSeries.Count > 1)
            {
                model.SeriesCancellation = await _service.QuoteCancellationAsync([.. model.RestOfSeries], HttpContext.RequestAborted);
            }
        }

        foreach (var traveler in booking.Travelers ?? [])
        {
            var item = await _contentManager.NewAsync(BookingsConstants.TravelerContentType);

            item.Merge(traveler.DeepClone());
            model.Travelers.Add(await displayManager.BuildDisplayAsync(item, updateModelAccessor.ModelUpdater, "Detail"));
        }

        return View(model);
    }

    /// <summary>
    /// Links each person of a booking to the party they are, such as the child who attends, or unlinks them.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> SaveAttendees(string itemId, [FromServices] CrestApps.OrchardCore.Parties.Services.IPartyDirectory directory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await _bookings.FindByIdAsync(itemId) is not { } booking)
        {
            return NotFound();
        }

        var chosen = new List<BookingAttendee>();

        // Each person's picker posts on its own, so one left empty doesn't move the others.
        var form = Request.HasFormContentType ? await Request.ReadFormAsync(HttpContext.RequestAborted) : null;

        for (var person = 0; form is not null && person < BookingDetailViewModel.MaxAttendees; person++)
        {
            if (CrestApps.OrchardCore.Parties.Models.PartyRef.TryParse(form[BookingDetailViewModel.AttendeeField + person].ToString(), out var party))
            {
                chosen.Add(new BookingAttendee { Person = person, Party = party });
            }
        }

        // Only parties that exist are kept: a value posted by hand can't link a person to nobody.
        var names = await directory.GetNamesAsync(chosen.Select(attendee => attendee.Party), HttpContext.RequestAborted);

        booking.Attendees = [.. chosen.Where(attendee => names.ContainsKey(attendee.Party))];
        booking.ModifiedUtc = _clock.UtcNow;

        await _bookings.UpdateAsync(booking, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The attendees were saved."]);

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    [HttpPost]
    public async Task<IActionResult> Complete(string itemId, bool noShow = false)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await _bookings.FindByIdAsync(itemId) is not { } booking)
        {
            return NotFound();
        }

        if (await _service.FinishAsync(booking, noShow, User.Identity?.Name, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(noShow ? H["The booking was marked as a no-show."] : H["The booking was completed."]);
        }
        else
        {
            await _notifier.WarningAsync(H["Only a confirmed booking can be completed."]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    [HttpPost]
    public Task<IActionResult> Cancel(string itemId, decimal? refund, string reason)
        => CancelAsync(itemId, refund, reason, restOfSeries: false);

    [HttpPost]
    public Task<IActionResult> CancelSeries(string itemId, decimal? refund, string reason)
        => CancelAsync(itemId, refund, reason, restOfSeries: true);

    private async Task<IActionResult> CancelAsync(string itemId, decimal? refund, string reason, bool restOfSeries)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await _bookings.FindByIdAsync(itemId) is not { } booking)
        {
            return NotFound();
        }

        // A refund that isn't a number binds as a model error and a null, which would mean the policy's refund.
        if (IsInvalid(nameof(refund)) || refund < 0m)
        {
            await _notifier.ErrorAsync(H["Enter the refund as a number, such as 120.50."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        var (succeeded, errors) = restOfSeries
            ? await _service.CancelRestOfSeriesAsync(booking, refund, reason, User.Identity?.Name, HttpContext.RequestAborted)
            : await _service.CancelAsync(booking, refund, reason, User.Identity?.Name, HttpContext.RequestAborted);

        if (succeeded)
        {
            await _notifier.SuccessAsync(restOfSeries
                ? H["The rest of the series was canceled, and the buyer was told."]
                : H["The booking was canceled, and the buyer was told."]);
        }

        // A canceled booking has errors too when its refund stopped before all of it went back.
        foreach (var error in errors)
        {
            await _notifier.ErrorAsync(H["{0}", error]);
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    [HttpPost]
    public async Task<IActionResult> ChargeBalance(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await _bookings.FindByIdAsync(itemId) is not { } booking)
        {
            return NotFound();
        }

        if (await _balances.FindByOrderAsync(booking.OrderId, HttpContext.RequestAborted) is not { Status: BookingBalanceStatus.Scheduled or BookingBalanceStatus.Failed } balance)
        {
            await _notifier.WarningAsync(H["Nothing is owed on this booking."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        var charge = await _charger.ChargeNowAsync(balance, HttpContext.RequestAborted);

        switch (charge.Status)
        {
            case BookingBalanceChargeStatus.Charged:
                await _notifier.SuccessAsync(H["The balance was charged to the card."]);
                break;
            case BookingBalanceChargeStatus.Processing:
                await _notifier.InformationAsync(H["The payment is being processed. The balance is marked as paid when it clears."]);
                break;
            case BookingBalanceChargeStatus.NotOwed:
                await _notifier.InformationAsync(H["{0}", charge.Message]);
                break;
            default:
                await _notifier.ErrorAsync(H["The balance wasn't charged: {0}", charge.Message]);
                break;
        }

        return RedirectToAction(nameof(Detail), new { itemId });
    }

    public async Task<IActionResult> Dates(string contentItemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await GetProductAsync(contentItemId) is not { } item)
        {
            return NotFound();
        }

        return View(await BuildDatesAsync(item, new BookingDatesViewModel()));
    }

    [HttpPost]
    [ActionName(nameof(Dates))]
    public async Task<IActionResult> DatesPost(string contentItemId, BookingDatesViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await GetProductAsync(contentItemId) is not { } item)
        {
            return NotFound();
        }

        // AddAsync saves the date, so a form that did not bind (a capacity too big for a number) is only checked: the
        // date's own errors show with the field's, and nothing is saved.
        if (!ModelState.IsValid)
        {
            foreach (var (field, error) in await _dates.CheckAddAsync(item, model.NewDate, model.NewTime, model.NewPrice?.ToString(CultureInfo.InvariantCulture), HttpContext.RequestAborted))
            {
                ModelState.AddModelError(field, error);
            }

            return View(await BuildDatesAsync(item, model));
        }

        var (slot, errors) = await _dates.AddAsync(item, model.NewDate, model.NewTime, model.NewCapacity, model.NewPrice?.ToString(CultureInfo.InvariantCulture), HttpContext.RequestAborted);

        foreach (var (field, error) in errors)
        {
            ModelState.AddModelError(field, error);
        }

        if (slot is null || !ModelState.IsValid)
        {
            return View(await BuildDatesAsync(item, model));
        }

        await _notifier.SuccessAsync(H["The date was added."]);

        return RedirectToAction(nameof(Dates), new { contentItemId });
    }

    [HttpPost]
    public async Task<IActionResult> UpdateDate(string itemId, int capacity, decimal? price, bool closed)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        if (await _slots.FindByIdAsync(itemId) is not { } slot)
        {
            return NotFound();
        }

        // A price that isn't a number binds as a model error and a null, which would clear the date's own price.
        if (IsInvalid(nameof(price)))
        {
            await _notifier.ErrorAsync(H["Enter the price as a number, such as 1200, or leave it empty for the product's."]);

            return RedirectToAction(nameof(Dates), new { contentItemId = slot.ContentItemId });
        }

        // What's booked already stays booked: the capacity can't go below it.
        if (await _dates.UpdateAsync(slot, capacity, price?.ToString(CultureInfo.InvariantCulture), closed, HttpContext.RequestAborted) is { } error)
        {
            await _notifier.ErrorAsync(H["{0}", error]);

            return RedirectToAction(nameof(Dates), new { contentItemId = slot.ContentItemId });
        }

        await _notifier.SuccessAsync(H["The date was changed."]);

        return RedirectToAction(nameof(Dates), new { contentItemId = slot.ContentItemId });
    }

    public async Task<IActionResult> Calendar(string month)
    {
        if (!await _authorizationService.AuthorizeAsync(User, BookingsPermissions.ManageBookings))
        {
            return Forbid();
        }

        var timeZone = await _capacity.GetTimeZoneAsync();
        var today = DateOnly.FromDateTime(await _capacity.GetLocalNowAsync());
        var first = DateOnly.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var chosen)
            ? new DateOnly(chosen.Year, chosen.Month, 1)
            : new DateOnly(today.Year, today.Month, 1);
        var fromUtc = BookingSchedule.GetStartUtc(BookingSchedule.ToKey(first), timeZone).Value;
        var toUtc = BookingSchedule.GetStartUtc(BookingSchedule.ToKey(first.AddMonths(1)), timeZone).Value;
        var slots = await _slots.ListAsync(contentItemId: null, fromUtc, toUtc, HttpContext.RequestAborted);
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var model = new BookingCalendarViewModel { Month = first };

        foreach (var slot in slots)
        {
            if (!titles.TryGetValue(slot.ContentItemId, out var title))
            {
                title = (await _contentManager.GetAsync(slot.ContentItemId, VersionOptions.Latest))?.DisplayText ?? slot.ContentItemId;
                titles[slot.ContentItemId] = title;
            }

            var start = BookingSchedule.GetLocalStart(slot.SlotKey) ?? BookingEmailSender.ToLocal(slot.StartsUtc, timeZone);
            var day = DateOnly.FromDateTime(start);

            if (!model.Days.TryGetValue(day, out var entries))
            {
                model.Days[day] = entries = [];
            }

            entries.Add(new BookingCalendarEntry(slot.ContentItemId, title, slot.SlotKey.Contains('T') ? start.ToString("t", CultureInfo.CurrentCulture) : null, slot.Held + slot.Sold, slot.Capacity, slot.Closed));
        }

        return View(model);
    }

    private bool IsInvalid(string key)
        => ModelState.GetFieldValidationState(key) == ModelValidationState.Invalid;

    private async Task<ContentItem> GetProductAsync(string contentItemId)
        => string.IsNullOrEmpty(contentItemId) || await _contentManager.GetAsync(contentItemId, VersionOptions.Latest) is not { } item || !item.Has<BookingPart>()
            ? null
            : item;

    private async Task<BookingDatesViewModel> BuildDatesAsync(ContentItem item, BookingDatesViewModel model)
    {
        model.ContentItemId = item.ContentItemId;
        model.Title = item.DisplayText;
        model.Part = item.TryGet<BookingPart>(out var part) ? part : new BookingPart();
        model.Currency = item.TryGet<CrestApps.OrchardCore.Products.Core.Models.ProductPart>(out var product) ? product.Currency : null;
        model.Slots = [.. await _slots.ListAsync(item.ContentItemId, _clock.UtcNow.AddDays(-1), _clock.UtcNow.AddDays(800), HttpContext.RequestAborted)];

        // Who waits for each full departure date, and who was offered places on it.
        if (model.Part.Kind == BookingKind.Departure && HttpContext.RequestServices?.GetService(typeof(IBookingWaitlistStore)) is IBookingWaitlistStore waitlist)
        {
            model.Waitlist = await waitlist.CountOpenAsync(item.ContentItemId, HttpContext.RequestAborted);
        }

        return model;
    }
}
