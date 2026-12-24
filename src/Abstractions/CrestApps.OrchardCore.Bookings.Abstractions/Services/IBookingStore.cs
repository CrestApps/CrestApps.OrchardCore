using CrestApps.Core.Services;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Stores bookings. Saving or deleting one runs every <see cref="IBookingHandler"/> inside the save.
/// </summary>
public interface IBookingStore : ICatalog<Booking>
{
    Task<IReadOnlyList<Booking>> ListByOrderAsync(string orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the held and requested bookings of a cart's unpaid orders for a product, which count as available to that cart.
    /// </summary>
    Task<IReadOnlyList<Booking>> ListHeldByCartAsync(string cartId, string contentItemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists unpaid bookings whose hold ended before <paramref name="utcNow"/>.
    /// </summary>
    Task<IReadOnlyList<Booking>> ListExpiredHoldsAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists requests the store hasn't answered yet.
    /// </summary>
    Task<IReadOnlyList<Booking>> ListRequestedAsync(int take, CancellationToken cancellationToken = default);

    Task<(int Count, IReadOnlyList<Booking> Bookings)> PageAsync(BookingQuery query, DateTime utcNow, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists every booking a person made, with their account or as a guest with their email, for a privacy request.
    /// </summary>
    /// <param name="userIds">The person's user IDs.</param>
    /// <param name="emails">The person's emails.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The person's bookings.</returns>
    Task<IReadOnlyList<Booking>> ListForPersonAsync(IEnumerable<string> userIds, IEnumerable<string> emails, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the bookings a party attends, such as the camps a child is booked on, the latest date first.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <param name="take">The most to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bookings.</returns>
    Task<IReadOnlyList<Booking>> ListByAttendeeAsync(PartyRef party, int take, CancellationToken cancellationToken = default);
}
