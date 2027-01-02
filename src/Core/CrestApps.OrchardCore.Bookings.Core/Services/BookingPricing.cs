using CrestApps.OrchardCore.Bookings.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Prices each date, night or time of a booking for the buyer: its own price, a weekend night's price, or else the
/// product's, then every <see cref="IBookingPriceProvider"/> in order. The cart line, the product page's dates and times,
/// and the split of a series' total all price through it, so the price shown is the price charged.
/// </summary>
public sealed class BookingPricing
{
    private readonly IBookingPriceProvider[] _providers;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public BookingPricing(IEnumerable<IBookingPriceProvider> providers, IHttpContextAccessor httpContextAccessor)
    {
        // OrderBy is stable: providers of the same order keep the order they were registered in.
        _providers = [.. (providers ?? []).OrderBy(provider => provider.Order)];
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Returns the price of each of the request's dates, nights or times, in the order given, in
    /// <see cref="BookingPriceRequest.Currency"/>.
    /// </summary>
    public async Task<IReadOnlyList<decimal>> GetPricesAsync(BookingPriceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Part);

        var keys = request.SlotKeys ?? [];
        var slots = (request.Slots ?? []).Where(slot => slot?.SlotKey is not null).GroupBy(slot => slot.SlotKey, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        // Converted only for a night that costs it: a stay without one can be sold where it has no exchange rate.
        var weekendPrice = request.Part.Kind == BookingKind.Nightly &&
            request.Part.WeekendPrice is { } weekend &&
            keys.Any(key => BookingSchedule.IsWeekendNight(key) && slots.GetValueOrDefault(key)?.Price is null)
            ? await ConvertAsync(request, weekend, cancellationToken)
            : (decimal?)null;

        var user = _httpContextAccessor?.HttpContext?.User;
        var prices = new List<decimal>(keys.Count);

        for (var index = 0; index < keys.Count; index++)
        {
            var key = keys[index];
            var slot = slots.GetValueOrDefault(key);

            // A date's own price, a weekend night at the weekend price, or else the product's.
            var price = slot?.Price is { } own
                ? await ConvertAsync(request, own, cancellationToken)
                : weekendPrice is { } night && BookingSchedule.IsWeekendNight(key) ? night : request.ProductPrice;

            if (_providers.Length > 0)
            {
                var context = new BookingPriceContext(request.Convert)
                {
                    ContentItem = request.ContentItem,
                    Part = request.Part,
                    SlotKey = key,
                    LocalStart = BookingSchedule.GetLocalStart(key) ?? default,
                    Slot = slot,
                    Index = index,
                    Count = keys.Count,
                    Occupancy = request.Occupancy,
                    People = Math.Max(1, request.People),
                    User = user,
                    Currency = request.Currency,
                    DefaultPrice = price,
                    Price = price,
                };

                foreach (var provider in _providers)
                {
                    await provider.PriceAsync(context, cancellationToken);
                }

                price = context.Price;
            }

            prices.Add(Math.Max(0m, price));
        }

        return prices;
    }

    private static Task<decimal> ConvertAsync(BookingPriceRequest request, decimal amount, CancellationToken cancellationToken)
        => amount == 0m || request.Convert is null ? Task.FromResult(amount) : request.Convert(amount, cancellationToken);
}

/// <summary>
/// The dates, nights or times of one booking to price together, and for what.
/// </summary>
public sealed class BookingPriceRequest
{
    /// <summary>
    /// Gets the product.
    /// </summary>
    public ContentItem ContentItem { get; init; }

    /// <summary>
    /// Gets the product's booking settings.
    /// </summary>
    public BookingPart Part { get; init; }

    /// <summary>
    /// Gets the date, night or time keys to price, such as the nights of a stay or the times of a series.
    /// </summary>
    public IReadOnlyList<string> SlotKeys { get; init; } = [];

    /// <summary>
    /// Gets the stored records of the dates that have one, with their own prices.
    /// </summary>
    public IReadOnlyList<BookingSlot> Slots { get; init; } = [];

    /// <summary>
    /// Gets the option chosen, or <see langword="null"/>.
    /// </summary>
    public BookingOccupancy Occupancy { get; init; }

    /// <summary>
    /// Gets how many people one unit is for.
    /// </summary>
    public int People { get; init; } = 1;

    /// <summary>
    /// Gets the currency to price in.
    /// </summary>
    public string Currency { get; init; }

    /// <summary>
    /// Gets the product's price for one date, already in <see cref="Currency"/>.
    /// </summary>
    public decimal ProductPrice { get; init; }

    /// <summary>
    /// Gets how an amount in the product's own currency becomes one in <see cref="Currency"/>, or <see langword="null"/>
    /// when they're the same.
    /// </summary>
    public Func<decimal, CancellationToken, Task<decimal>> Convert { get; init; }
}
