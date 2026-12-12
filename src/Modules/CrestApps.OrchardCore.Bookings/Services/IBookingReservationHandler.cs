using CrestApps.OrchardCore.Bookings.Models;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Reserves what a booking takes outside Bookings itself, such as the resource calendar of a field, when its dates are held.
/// <see cref="BookingCapacityService.HoldAsync"/> asks every handler, under the product's capacity lock and after its own
/// capacity check; when one refuses, the hold fails and nothing is held. The Bookings Calendar feature reserves the
/// product's resource calendar this way.
/// </summary>
public interface IBookingReservationHandler
{
    /// <summary>
    /// Reserves what the booking takes, or refuses it.
    /// </summary>
    /// <param name="booking">The booking being held. It may not be saved yet.</param>
    /// <param name="part">The product's booking settings.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the booking can't be reserved, or <see langword="null"/> when it was, or there was nothing to reserve.</returns>
    Task<string> ReserveAsync(Booking booking, BookingPart part, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets go of what a hold reserved when the booking is given up before it was saved, such as when another line of the
    /// same order can't be booked. A saved booking lets go of it when it is canceled, expires or is deleted.
    /// </summary>
    /// <param name="booking">The booking.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task CancelAsync(Booking booking, CancellationToken cancellationToken = default);
}
