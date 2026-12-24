using CrestApps.Core.Support;
using CrestApps.OrchardCore.Bookings.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// Capacity per product and date, with holds: an unpaid order holds its dates, a paid one takes them, and a canceled or
/// expired one gives them back, the way stock is held, sold and released. A departure can only be booked on the dates
/// the store added; a night or a time slot on any date the product's rules offer.
/// </summary>
public sealed class BookingCapacityService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly IBookingSlotStore _slots;
    private readonly IBookingStore _bookings;
    private readonly ISession _session;
    private readonly IDistributedLock _distributedLock;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IBookingSlotFilter[] _slotFilters;
    private readonly IBookingReservationHandler[] _reservationHandlers;
    private readonly BookingWaitlistService _waitlist;

    private TimeZoneInfo _timeZone;

    public BookingCapacityService(
        IBookingSlotStore slots,
        IBookingStore bookings,
        ISession session,
        IDistributedLock distributedLock,
        ISiteService siteService,
        IClock clock,
        ILogger<BookingCapacityService> logger,
        IEnumerable<IBookingSlotFilter> slotFilters = null,
        IEnumerable<IBookingReservationHandler> reservationHandlers = null,
        BookingWaitlistService waitlist = null)
    {
        _slots = slots;
        _bookings = bookings;
        _session = session;
        _distributedLock = distributedLock;
        _siteService = siteService;
        _clock = clock;
        _logger = logger;
        _slotFilters = slotFilters?.ToArray() ?? [];
        _reservationHandlers = reservationHandlers?.ToArray() ?? [];
        _waitlist = waitlist;
    }

    /// <summary>
    /// Returns the site's time zone, which dates are in.
    /// </summary>
    public async Task<TimeZoneInfo> GetTimeZoneAsync()
    {
        if (_timeZone is not null)
        {
            return _timeZone;
        }

        var site = await _siteService.GetSiteSettingsAsync();

        _timeZone = !string.IsNullOrEmpty(site?.TimeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(site.TimeZoneId, out var timeZone)
            ? timeZone
            : TimeZoneInfo.Utc;

        return _timeZone;
    }

    /// <summary>
    /// Returns the time now in the site's time zone.
    /// </summary>
    public async Task<DateTime> GetLocalNowAsync()
        => TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, await GetTimeZoneAsync());

    /// <summary>
    /// Returns the store's own dates for these keys, such as a departure's, with their prices and counts.
    /// </summary>
    public Task<IReadOnlyList<BookingSlot>> ListSlotsAsync(string contentItemId, IReadOnlyList<string> slotKeys, CancellationToken cancellationToken = default)
        => _slots.ListAsync(contentItemId, slotKeys, cancellationToken);

    /// <summary>
    /// Returns how much is left on the fullest of the dates, counting what the cart's own unpaid orders hold as its own.
    /// </summary>
    public async Task<int> GetRemainingAsync(string contentItemId, BookingPart part, IReadOnlyList<string> slotKeys, string cartId, CancellationToken cancellationToken = default)
    {
        var remaining = await GetRemainingByKeyAsync(contentItemId, part, slotKeys, cartId, cancellationToken);

        return remaining.Count == 0 ? 0 : remaining.Values.Min();
    }

    /// <summary>
    /// Returns how much is left on each of the dates or times, counting what the cart's own unpaid orders hold as its own, so
    /// a page can say which times of a series are full.
    /// </summary>
    public Task<IReadOnlyDictionary<string, int>> GetRemainingByKeyAsync(string contentItemId, BookingPart part, IReadOnlyList<string> slotKeys, string cartId, CancellationToken cancellationToken = default)
        => GetRemainingByKeyAsync(contentItemId, part, slotKeys, cartId, waitlistEntryId: null, cancellationToken);

    /// <summary>
    /// Returns how much is left on each of the dates or times, counting what the cart's own unpaid orders hold as its own,
    /// and the places offered to the waitlist entry the line books, while its offer is open.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, int>> GetRemainingByKeyAsync(string contentItemId, BookingPart part, IReadOnlyList<string> slotKeys, string cartId, string waitlistEntryId, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);

        if (slotKeys is not { Count: > 0 })
        {
            return result;
        }

        var slots = await _slots.ListAsync(contentItemId, slotKeys, cancellationToken);
        var own = await _bookings.ListHeldByCartAsync(cartId, contentItemId, cancellationToken);
        var closed = await GetClosedKeysAsync(contentItemId, part, slotKeys, cancellationToken);
        var offer = _waitlist is null || string.IsNullOrEmpty(waitlistEntryId)
            ? null
            : await _waitlist.FindOfferAsync(new Booking { WaitlistEntryId = waitlistEntryId, ContentItemId = contentItemId, SlotKeys = [.. slotKeys] }, cancellationToken);

        foreach (var key in slotKeys)
        {
            var slot = slots.FirstOrDefault(candidate => string.Equals(candidate.SlotKey, key, StringComparison.Ordinal));
            var ownSeats = own.Where(booking => booking.SlotKeys.Contains(key)).Sum(booking => booking.Seats);

            // A time the cart already holds stays its own, even when what it reserved, such as a resource calendar, now
            // shows that time as taken.
            var left = closed.Contains(key) && ownSeats == 0 ? 0 : slot is null
                ? part.Kind == BookingKind.Departure ? 0 : Math.Max(0, part.Capacity)
                : slot.Closed ? 0 : slot.Remaining + ownSeats + GetOfferedSeats(offer, slot);

            result[key] = result.TryGetValue(key, out var known) ? Math.Min(known, left) : left;
        }

        return result;
    }

    /// <summary>
    /// Holds a booking's dates, all or none. Returns whether it did.
    /// </summary>
    public async Task<bool> HoldAsync(Booking booking, BookingPart part, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(part);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(GetLockKey(booking.ContentItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return false;
        }

        BookingWaitlistEntry offer;

        await using (locker)
        {
            if ((await GetClosedKeysAsync(booking.ContentItemId, part, booking.SlotKeys, cancellationToken)).Count > 0)
            {
                return false;
            }

            var slots = (await _slots.ListAsync(booking.ContentItemId, booking.SlotKeys, cancellationToken)).ToList();
            var timeZone = await GetTimeZoneAsync();

            // Places offered to the person from a date's waitlist are theirs to book, and only theirs.
            offer = _waitlist is null ? null : await _waitlist.FindOfferAsync(booking, cancellationToken);
            var created = new List<BookingSlot>();

            foreach (var key in booking.SlotKeys)
            {
                var slot = slots.FirstOrDefault(candidate => string.Equals(candidate.SlotKey, key, StringComparison.Ordinal));

                if (slot is null)
                {
                    // A departure is only on the dates the store added; a night or a time slot is made when first held.
                    if (part.Kind == BookingKind.Departure || GetStartUtc(key, timeZone) is not { } startsUtc)
                    {
                        return false;
                    }

                    slot = new BookingSlot
                    {
                        ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                        ContentItemId = booking.ContentItemId,
                        SlotKey = key,
                        StartsUtc = startsUtc,
                        Capacity = Math.Max(0, part.Capacity),
                    };

                    created.Add(slot);
                    slots.Add(slot);
                }

                if (slot.Closed || slot.Remaining + GetOfferedSeats(offer, slot) < booking.Seats)
                {
                    return false;
                }
            }

            // What the booking takes elsewhere, such as a resource calendar, is reserved last, still under this lock, so a
            // booking refused there holds nothing here.
            if (!await ReserveAsync(booking, part, cancellationToken))
            {
                return false;
            }

            var now = _clock.UtcNow;

            foreach (var key in booking.SlotKeys)
            {
                var slot = slots.First(candidate => string.Equals(candidate.SlotKey, key, StringComparison.Ordinal));

                slot.Offered = Math.Max(0, slot.Offered - GetOfferedSeats(offer, slot));
                slot.Held += booking.Seats;
                slot.ModifiedUtc = now;

                if (created.Contains(slot))
                {
                    await _slots.CreateAsync(slot, cancellationToken);
                }
                else
                {
                    await _slots.UpdateAsync(slot, cancellationToken);
                }
            }

            if (offer is not null)
            {
                await _waitlist.MarkBookedAsync(offer, booking, cancellationToken);
            }

            // Written before the lock is let go, so the next checkout sees what this one holds.
            await _session.FlushAsync(cancellationToken);
        }

        // Places offered and not booked, such as when fewer people booked than were offered them, pass to the next person.
        if (offer is not null && offer.People > booking.Seats)
        {
            await _waitlist.OfferAsync(booking.ContentItemId, booking.SlotKeys, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Gives back what a booking that was never saved held: its dates and what it reserved elsewhere, such as a resource
    /// calendar. Used when an order's other line can't be booked.
    /// </summary>
    public async Task CancelHoldAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        await ReturnHoldAsync(booking, cancellationToken);

        foreach (var handler in _reservationHandlers)
        {
            await handler.CancelAsync(booking, cancellationToken);
        }
    }

    /// <summary>
    /// Gives back what a booking held so its order can be booked again, such as when the order's lines change: places it
    /// took from a waitlist offer that is still open are kept for the person again, and the rest is free.
    /// </summary>
    public async Task ReturnHoldAsync(Booking booking, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(booking);

        var reopened = _waitlist is null ? null : await _waitlist.ReopenOfferAsync(booking, cancellationToken);

        await ChangeAsync(booking, slot =>
        {
            slot.Held = Math.Max(0, slot.Held - booking.Seats);

            if (reopened is not null && string.Equals(slot.SlotKey, reopened.SlotKey, StringComparison.Ordinal))
            {
                slot.Offered += reopened.People;
            }
        }, freed: true, cancellationToken);
    }

    private async Task<bool> ReserveAsync(Booking booking, BookingPart part, CancellationToken cancellationToken)
    {
        var reserved = new List<IBookingReservationHandler>();

        foreach (var handler in _reservationHandlers)
        {
            var problem = await handler.ReserveAsync(booking, part, cancellationToken);

            if (problem is null)
            {
                reserved.Add(handler);

                continue;
            }

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Booking '{BookingId}' of '{ContentItemId}' couldn't be reserved: {Problem}", booking.ItemId, booking.ContentItemId, problem.SanitizeLogValue());
            }

            // All or none: what the handlers before it reserved is let go.
            foreach (var done in reserved)
            {
                await done.CancelAsync(booking, cancellationToken);
            }

            return false;
        }

        return true;
    }

    /// <summary>
    /// Returns which of the dates or times another feature closes, such as the Bookings Calendar feature closing what's busy
    /// on a calendar or what a full resource calendar can't take, so a page can show them as full.
    /// </summary>
    public Task<HashSet<string>> GetClosedSlotKeysAsync(string contentItemId, BookingPart part, IReadOnlyList<string> slotKeys, CancellationToken cancellationToken = default)
        => GetClosedKeysAsync(contentItemId, part, slotKeys, cancellationToken);

    // The dates and times another feature closes, such as the Bookings Calendar feature closing what's busy on a calendar.
    private async Task<HashSet<string>> GetClosedKeysAsync(string contentItemId, BookingPart part, IReadOnlyList<string> slotKeys, CancellationToken cancellationToken)
    {
        var closed = new HashSet<string>(StringComparer.Ordinal);

        if (_slotFilters.Length == 0)
        {
            return closed;
        }

        var timeZone = await GetTimeZoneAsync();

        foreach (var filter in _slotFilters)
        {
            closed.UnionWith(await filter.GetClosedSlotKeysAsync(contentItemId, part, slotKeys, timeZone, cancellationToken));
        }

        return closed;
    }

    /// <summary>
    /// Turns a booking's hold into seats taken, once its order is paid.
    /// </summary>
    public Task CommitAsync(Booking booking, CancellationToken cancellationToken = default)
        => ChangeAsync(booking, slot =>
        {
            slot.Held = Math.Max(0, slot.Held - booking.Seats);
            slot.Sold += booking.Seats;
        }, freed: false, cancellationToken);

    /// <summary>
    /// Counts the seats of a booking paid after its hold ran out, when its dates were full by then, as taken: the dates
    /// show they're sold over capacity, and canceling the booking later gives the seats back.
    /// </summary>
    public Task SellOverCapacityAsync(Booking booking, CancellationToken cancellationToken = default)
        => ChangeAsync(booking, slot => slot.Sold += booking.Seats, freed: false, cancellationToken);

    /// <summary>
    /// Gives a booking's dates back: what it held, or, with <paramref name="sold"/>, what it took. Places that free up on a
    /// departure are offered to its date's waitlist.
    /// </summary>
    public Task ReleaseAsync(Booking booking, bool sold, CancellationToken cancellationToken = default)
        => ChangeAsync(booking, slot =>
        {
            if (sold)
            {
                slot.Sold = Math.Max(0, slot.Sold - booking.Seats);
            }
            else
            {
                slot.Held = Math.Max(0, slot.Held - booking.Seats);
            }
        }, freed: true, cancellationToken);

    private async Task ChangeAsync(Booking booking, Action<BookingSlot> change, bool freed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(GetLockKey(booking.ContentItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            throw new TimeoutException($"The dates of '{booking.ContentItemId}' are being changed elsewhere; try again.");
        }

        await using (locker)
        {
            var now = _clock.UtcNow;

            foreach (var slot in await _slots.ListAsync(booking.ContentItemId, booking.SlotKeys, cancellationToken))
            {
                change(slot);
                slot.ModifiedUtc = now;

                await _slots.UpdateAsync(slot, cancellationToken);
            }

            await _session.FlushAsync(cancellationToken);
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("The dates of booking '{BookingId}' were changed.", booking.ItemId);
        }

        // Offered once the lock is let go: the waitlist takes the same lock.
        if (freed && _waitlist is not null)
        {
            await _waitlist.OfferAsync(booking.ContentItemId, booking.SlotKeys, cancellationToken);
        }
    }

    // The places a waitlist offer keeps on a date for the person booking from it.
    private static int GetOfferedSeats(BookingWaitlistEntry offer, BookingSlot slot)
        => offer is not null && string.Equals(offer.SlotKey, slot.SlotKey, StringComparison.Ordinal)
            ? Math.Min(offer.People, slot.Offered)
            : 0;

    internal static DateTime? GetStartUtc(string slotKey, TimeZoneInfo timeZone)
        => BookingSchedule.GetStartUtc(slotKey, timeZone);

    /// <summary>
    /// Returns the key of the lock a product's dates are changed under.
    /// </summary>
    internal static string GetLockKey(string contentItemId)
        => "BOOKING_SLOTS_" + contentItemId;
}
