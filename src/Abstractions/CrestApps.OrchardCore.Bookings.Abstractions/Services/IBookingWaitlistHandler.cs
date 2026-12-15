using CrestApps.OrchardCore.Bookings.Models;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Hears about a departure's waitlist once each change is saved, such as to tell the person: the Bookings feature e-mails
/// them when they join and when places are offered to them. A handler that fails is logged and doesn't undo the change.
/// </summary>
public interface IBookingWaitlistHandler
{
    /// <summary>
    /// Runs when someone joined a date's waitlist.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task JoinedAsync(BookingWaitlistEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Runs when places were offered to someone, and are kept for them until <see cref="BookingWaitlistEntry.OfferExpiresUtc"/>.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OfferedAsync(BookingWaitlistEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Runs when an offer ended unbooked, and its places passed on.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OfferExpiredAsync(BookingWaitlistEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
