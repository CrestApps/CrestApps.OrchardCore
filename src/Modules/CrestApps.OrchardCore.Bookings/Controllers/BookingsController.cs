using System.Globalization;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Bookings.ViewModels;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Bookings.Controllers;

/// <summary>
/// The storefront's booking pages: a search for what has room on the dates a shopper picks, and the request a buyer
/// sends for bookings the store confirms first.
/// </summary>
public sealed class BookingsController : Controller
{
    private readonly IShapeFactory _shapeFactory;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public BookingsController(IShapeFactory shapeFactory, INotifier notifier, IHtmlLocalizer<BookingsController> htmlLocalizer)
    {
        _shapeFactory = shapeFactory;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [HttpGet("bookings", Name = "BookingSearch")]
    public async Task<IActionResult> Search(
        string from,
        string to,
        int people,
        [FromServices] BookingAvailabilitySearch search)
    {
        people = Math.Clamp(people, 1, BookingAvailabilitySearch.MaxPeople);

        var results = new List<BookingSearchResult>();
        var searched = BookingSchedule.TryParseDate(from, out var fromDate);

        if (searched)
        {
            var toDate = BookingSchedule.TryParseDate(to, out var parsedTo) && parsedTo > fromDate ? parsedTo : fromDate.AddDays(1);

            foreach (var found in await search.SearchAsync(fromDate, toDate, people, HttpContext.RequestAborted))
            {
                results.Add(new BookingSearchResult(
                    found.Item.ContentItemId,
                    found.Item.DisplayText,
                    found.DisplayRouteValues is null ? null : Url.RouteUrl(found.DisplayRouteValues),
                    found.Date,
                    found.Part.Kind == BookingKind.TimeSlot ? found.LocalStart.ToString("f", CultureInfo.CurrentCulture) : found.LocalStart.ToString("D", CultureInfo.CurrentCulture),
                    found.Remaining));
            }
        }

        return View(await _shapeFactory.CreateAsync<BookingSearchViewModel>("BookingSearch", model =>
        {
            model.From = from;
            model.To = to;
            model.People = people;
            model.Searched = searched;
            model.Results = results;
        }));
    }

    [HttpGet("bookings/request", Name = "BookingRequest")]
    public async Task<IActionResult> RequestBooking()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Challenge();
        }

        return View("Request", await _shapeFactory.CreateAsync<BookingRequestViewModel>("BookingRequest", _ => { }));
    }

    [HttpPost("bookings/request")]
    [ValidateAntiForgeryToken]
    [ActionName(nameof(RequestBooking))]
    public async Task<IActionResult> RequestBookingPost(BookingRequestViewModel model, [FromServices] IOrderRequestService requests)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Challenge();
        }

        var (order, problems) = await requests.RequestAsync(User, model?.Message, HttpContext.RequestAborted);

        if (order is null)
        {
            return View("Request", await _shapeFactory.CreateAsync<BookingRequestViewModel>("BookingRequest", form =>
            {
                form.Message = model?.Message;
                form.Problems = problems;
            }));
        }

        await _notifier.SuccessAsync(H["Thanks: we've got your request, {0}. We'll email you when it's confirmed, with a link to pay.", order.OrderNumber]);

        return RedirectToRoute("AccountOrder", new { orderId = order.ItemId });
    }
}

public class BookingRequestViewModel
{
    public string Message { get; set; }

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IReadOnlyList<string> Problems { get; set; } = [];
}
