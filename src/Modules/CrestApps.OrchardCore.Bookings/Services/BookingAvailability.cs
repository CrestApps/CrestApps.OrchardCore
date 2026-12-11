using CrestApps.OrchardCore.Bookings.Models;
using Microsoft.AspNetCore.Routing;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// A bookable product with room on the dates a shopper picked.
/// </summary>
/// <param name="Item">The product.</param>
/// <param name="Part">Its booking settings.</param>
/// <param name="Date">The first date or time with room: the departure, the stay's first night or the time slot (its slot key).</param>
/// <param name="End">A stay's check-out date, or <see langword="null"/>.</param>
/// <param name="Remaining">How many places, rooms or seats are left.</param>
/// <param name="LocalStart">When it starts, in the store's time zone.</param>
/// <param name="DisplayRouteValues">The route of the product's page with the date picked, or <see langword="null"/>.</param>
public sealed record BookingAvailability(ContentItem Item, BookingPart Part, string Date, string End, int Remaining, DateTime LocalStart, RouteValueDictionary DisplayRouteValues);
