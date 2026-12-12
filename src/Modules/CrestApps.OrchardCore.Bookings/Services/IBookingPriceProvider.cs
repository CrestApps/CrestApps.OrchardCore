namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Changes or replaces the price of a booking's date, night or time for the buyer, such as a peak-hour or weekend rate, or
/// a lower price for members. <see cref="BookingPricing"/> asks every provider in <see cref="Order"/>, lowest first, for
/// each date, night or time: when the cart line is priced, when the product page lists its dates and times, and when a
/// series' total is split across its times. Each provider sees the price the ones before it left.
/// </summary>
/// <remarks>
/// Register one with <c>services.AddScoped&lt;IBookingPriceProvider, MyPriceProvider&gt;()</c>. A provider that doesn't
/// deal with a product leaves <see cref="BookingPriceContext.Price"/> as it is.
/// </remarks>
public interface IBookingPriceProvider
{
    /// <summary>
    /// Gets when the provider runs, lowest first. Providers of the same order run in the order they were registered.
    /// </summary>
    int Order
        => 0;

    /// <summary>
    /// Changes <see cref="BookingPriceContext.Price"/>, or leaves it as it is.
    /// </summary>
    /// <param name="context">The date, night or time being priced, for whom, and its price so far.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task PriceAsync(BookingPriceContext context, CancellationToken cancellationToken = default);
}
