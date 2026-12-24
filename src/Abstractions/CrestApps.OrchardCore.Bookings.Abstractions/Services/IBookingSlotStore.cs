using CrestApps.Core.Services;
using CrestApps.OrchardCore.Bookings.Models;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Stores the dates of booked products (<see cref="BookingSlot"/>): one record for each product and date or time, with
/// its capacity, what is held and sold, and its own price.
/// </summary>
public interface IBookingSlotStore : ICatalog<BookingSlot>
{
    Task<BookingSlot> FindAsync(string contentItemId, string slotKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BookingSlot>> ListAsync(string contentItemId, IEnumerable<string> slotKeys, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a product's dates that start in a range, the earliest first. Without a product, every product's.
    /// </summary>
    Task<IReadOnlyList<BookingSlot>> ListAsync(string contentItemId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
}
