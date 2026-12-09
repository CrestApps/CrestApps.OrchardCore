using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Bookings.Calendar;

/// <summary>
/// Puts every booking on the Bookings calendar, such as the bookings made before the Calendars feature was turned on.
/// The Bookings calendar page's Sync button and the <c>syncBookingCalendar</c> AI tool both use it.
/// </summary>
internal sealed class BookingCalendarSync
{
    private const int PageSize = 200;
    private const int MaxPages = 500;

    private readonly BookingCalendarHandler _handler;
    private readonly IBookingStore _bookingStore;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookingCalendarSync"/> class.
    /// </summary>
    /// <param name="handler">The handler that keeps a booking's calendar event.</param>
    /// <param name="bookingStore">The booking store.</param>
    /// <param name="clock">The clock.</param>
    public BookingCalendarSync(
        BookingCalendarHandler handler,
        IBookingStore bookingStore,
        IClock clock)
    {
        _handler = handler;
        _bookingStore = bookingStore;
        _clock = clock;
    }

    /// <summary>
    /// Adds or updates the calendar event of every booking, held ones included.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the run.</param>
    /// <returns>How many bookings were added or updated, or <see langword="null"/> when the Bookings calendar couldn't be created.</returns>
    public async Task<int?> SyncAllAsync(CancellationToken cancellationToken = default)
    {
        if (await _handler.GetCalendarAsync() is null)
        {
            return null;
        }

        var changed = 0;
        var utcNow = _clock.UtcNow;

        // The default listing leaves out unpaid orders, so the held bookings are listed on their own.
        foreach (var query in new[] { new BookingQuery(), new BookingQuery { Status = BookingStatus.Held } })
        {
            for (var page = 0; page < MaxPages; page++)
            {
                var (_, bookings) = await _bookingStore.PageAsync(query, utcNow, page * PageSize, PageSize, cancellationToken);

                foreach (var booking in bookings)
                {
                    if (await _handler.SyncAsync(booking))
                    {
                        changed++;
                    }
                }

                if (bookings.Count < PageSize)
                {
                    break;
                }
            }
        }

        return changed;
    }
}
