using System.Security.Claims;
using CrestApps.OrchardCore.Bookings.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// One date, night or time of a booking being priced for a buyer. <see cref="Price"/> starts at
/// <see cref="DefaultPrice"/>, and each <see cref="IBookingPriceProvider"/> may change it.
/// </summary>
/// <remarks>
/// A price here is what the date costs, in <see cref="Currency"/>: for each person when the product is priced per person
/// (<see cref="BookingPart.PricePerPerson"/>), else for each unit, such as a room or a field. An option's price change
/// (<see cref="BookingOccupancy.PriceAdjustment"/>) is added once a booking after the dates are priced, and isn't part of it.
/// </remarks>
public sealed class BookingPriceContext
{
    private readonly Func<decimal, CancellationToken, Task<decimal>> _convert;

    public BookingPriceContext(Func<decimal, CancellationToken, Task<decimal>> convert = null)
    {
        _convert = convert;
    }

    /// <summary>
    /// Gets the product.
    /// </summary>
    public ContentItem ContentItem { get; init; }

    /// <summary>
    /// Gets the product's booking settings.
    /// </summary>
    public BookingPart Part { get; init; }

    /// <summary>
    /// Gets the date, night or time: <c>yyyy-MM-dd</c>, or <c>yyyy-MM-ddTHH:mm</c> for a time slot, in the site's time zone.
    /// </summary>
    public string SlotKey { get; init; }

    /// <summary>
    /// Gets when the date, night or time starts, as the site's clock reads then, such as 18:00 on a Saturday.
    /// </summary>
    public DateTime LocalStart { get; init; }

    /// <summary>
    /// Gets the date's stored record, with its own price and what's left, or <see langword="null"/> for a night or a time
    /// no one has held yet.
    /// </summary>
    public BookingSlot Slot { get; init; }

    /// <summary>
    /// Gets where the date is among the dates being priced together, from 0: the night of a stay, or the time of a series.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets how many dates are being priced together: the nights of a stay, or the times of a series; 1 for one date.
    /// </summary>
    public int Count { get; init; } = 1;

    /// <summary>
    /// Gets the option the buyer chose, such as a double room, or <see langword="null"/> when there's none or, on the
    /// product page, before one is chosen.
    /// </summary>
    public BookingOccupancy Occupancy { get; init; }

    /// <summary>
    /// Gets how many people one unit is for.
    /// </summary>
    public int People { get; init; } = 1;

    /// <summary>
    /// Gets the buyer, or <see langword="null"/> outside a request. An anonymous buyer has no identity.
    /// </summary>
    public ClaimsPrincipal User { get; init; }

    /// <summary>
    /// Gets the currency <see cref="Price"/> is in: the cart line's when a line is priced, else the product's.
    /// </summary>
    public string Currency { get; init; }

    /// <summary>
    /// Gets the price before any provider: the date's own price, a weekend night's price, or else the product's.
    /// </summary>
    public decimal DefaultPrice { get; init; }

    /// <summary>
    /// Gets or sets the date's price, in <see cref="Currency"/>. A negative price is taken as free.
    /// </summary>
    public decimal Price { get; set; }

    /// <summary>
    /// Converts an amount in the product's own currency into <see cref="Currency"/>, as a price, such as a member rate
    /// kept in the store's currency.
    /// </summary>
    public Task<decimal> ConvertAsync(decimal amount, CancellationToken cancellationToken = default)
        => amount == 0m || _convert is null ? Task.FromResult(amount) : _convert(amount, cancellationToken);
}
