using CrestApps.OrchardCore.Bookings.Indexes;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// The waitlist of a full departure date. Someone joins while the date is full; when places free up, the first person
/// waiting is offered them once enough are free for their party, and the places are kept for them, as
/// <see cref="BookingSlot.Offered"/>, for the product's offer hours. They book the places from the offer's link; an offer
/// that ends unbooked passes the places to the next person. Every change of a date's places runs under the lock
/// <see cref="BookingCapacityService"/> holds its dates with.
/// </summary>
public sealed class BookingWaitlistService
{
    private const int MaxPeople = 50;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly IBookingWaitlistStore _entries;
    private readonly IBookingSlotStore _slots;
    private readonly IContentManager _contentManager;
    private readonly ISession _session;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IBookingWaitlistHandler[] _handlers;

    public BookingWaitlistService(
        IBookingWaitlistStore entries,
        IBookingSlotStore slots,
        IContentManager contentManager,
        ISession session,
        IDistributedLock distributedLock,
        IClock clock,
        ILogger<BookingWaitlistService> logger,
        IEnumerable<IBookingWaitlistHandler> handlers = null)
    {
        _entries = entries;
        _slots = slots;
        _contentManager = contentManager;
        _session = session;
        _distributedLock = distributedLock;
        _clock = clock;
        _logger = logger;
        _handlers = handlers?.ToArray() ?? [];
    }

    /// <summary>
    /// Puts someone on a full departure date's waitlist.
    /// </summary>
    /// <param name="item">The booking product.</param>
    /// <param name="slotKey">The date.</param>
    /// <param name="people">How many places are wanted.</param>
    /// <param name="name">The person's name.</param>
    /// <param name="email">The address offers are sent to.</param>
    /// <param name="userId">The signed-in user, or <see langword="null"/>.</param>
    /// <param name="attendees">Who the places are for, when known.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they joined, and the entry when they did.</returns>
    public async Task<(BookingWaitlistJoinResult Result, BookingWaitlistEntry Entry)> JoinAsync(
        ContentItem item,
        string slotKey,
        int people,
        string name,
        string email,
        string userId,
        IReadOnlyList<PartyRef> attendees = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (!IsWaitlisted(item, out _))
        {
            return (BookingWaitlistJoinResult.NoWaitlist, null);
        }

        if (string.IsNullOrWhiteSpace(email) || !EmailAddresses.IsValid(email.Trim()))
        {
            return (BookingWaitlistJoinResult.NoEmail, null);
        }

        var slot = await _slots.FindAsync(item.ContentItemId, slotKey?.Trim(), cancellationToken);

        if (slot is null || slot.Closed || slot.StartsUtc <= _clock.UtcNow)
        {
            return (BookingWaitlistJoinResult.NoSuchDate, null);
        }

        people = Math.Clamp(people, 1, MaxPeople);

        if (slot.Remaining >= people)
        {
            return (BookingWaitlistJoinResult.NotFull, null);
        }

        var address = BookingIndex.NormalizeEmail(email);
        var open = await _entries.ListOpenAsync(item.ContentItemId, [slot.SlotKey], cancellationToken);

        if (open.Any(entry => string.Equals(BookingIndex.NormalizeEmail(entry.CustomerEmail), address, StringComparison.Ordinal) ||
            !string.IsNullOrEmpty(userId) && string.Equals(entry.UserId, userId, StringComparison.Ordinal)))
        {
            return (BookingWaitlistJoinResult.AlreadyWaiting, null);
        }

        var entry = new BookingWaitlistEntry
        {
            ItemId = global::OrchardCore.IdGenerator.GenerateId(),
            ContentItemId = item.ContentItemId,
            Title = item.DisplayText,
            SlotKey = slot.SlotKey,
            StartsUtc = slot.StartsUtc,
            People = people,
            UserId = string.IsNullOrEmpty(userId) ? null : userId,
            CustomerName = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            CustomerEmail = email.Trim(),
            Attendees = [.. (attendees ?? [])
                .Where(party => !party.IsEmpty)
                .Distinct()
                .Take(people)
                .Select((party, person) => new BookingAttendee { Person = person, Party = party })],
            Status = BookingWaitlistStatus.Waiting,
            CreatedUtc = _clock.UtcNow,
        };

        await _entries.CreateAsync(entry, cancellationToken);
        await _session.FlushAsync(cancellationToken);

        await _handlers.InvokeAsync((handler, joined) => handler.JoinedAsync(joined, cancellationToken), entry, _logger);

        return (BookingWaitlistJoinResult.Joined, entry);
    }

    /// <summary>
    /// Offers the free places of a product's dates to the people waiting for them: the first person waiting on each date
    /// is offered places once enough are free for their party, then the next, while places are left.
    /// </summary>
    /// <param name="contentItemId">The booking product.</param>
    /// <param name="slotKeys">The dates whose places may have freed up.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many people were offered places.</returns>
    public async Task<int> OfferAsync(string contentItemId, IReadOnlyList<string> slotKeys, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(contentItemId) || slotKeys is not { Count: > 0 })
        {
            return 0;
        }

        // Most dates have nobody waiting: that is found without reading the product or taking the lock.
        if (!(await _entries.ListOpenAsync(contentItemId, slotKeys, cancellationToken)).Any(entry => entry.Status == BookingWaitlistStatus.Waiting))
        {
            return 0;
        }

        var item = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (item is null || !IsWaitlisted(item, out var part))
        {
            return 0;
        }

        var offered = new List<BookingWaitlistEntry>();
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(BookingCapacityService.GetLockKey(contentItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // The background task offers them on its next run.
            _logger.LogWarning("The waitlist of '{ContentItemId}' wasn't offered places: its dates are being changed elsewhere.", contentItemId);

            return 0;
        }

        await using (locker)
        {
            var now = _clock.UtcNow;
            var waiting = (await _entries.ListOpenAsync(contentItemId, slotKeys, cancellationToken))
                .Where(entry => entry.Status == BookingWaitlistStatus.Waiting)
                .ToList();

            foreach (var slot in await _slots.ListAsync(contentItemId, waiting.Select(entry => entry.SlotKey), cancellationToken))
            {
                if (slot.Closed || slot.StartsUtc <= now)
                {
                    continue;
                }

                var changed = false;

                // First come, first offered: someone whose party doesn't fit yet keeps their place in the line.
                foreach (var entry in waiting.Where(entry => string.Equals(entry.SlotKey, slot.SlotKey, StringComparison.Ordinal)))
                {
                    if (slot.Remaining < entry.People)
                    {
                        break;
                    }

                    var expires = now.AddHours(Math.Max(1, part.WaitlistOfferHours));

                    entry.Status = BookingWaitlistStatus.Offered;
                    entry.OfferedUtc = now;
                    entry.OfferExpiresUtc = expires < slot.StartsUtc ? expires : slot.StartsUtc;
                    slot.Offered += entry.People;
                    changed = true;

                    await _entries.UpdateAsync(entry, cancellationToken);
                    offered.Add(entry);
                }

                if (changed)
                {
                    slot.ModifiedUtc = now;

                    await _slots.UpdateAsync(slot, cancellationToken);
                }
            }

            // Written before the lock is let go, so the next checkout sees the places kept for them.
            await _session.FlushAsync(cancellationToken);
        }

        foreach (var entry in offered)
        {
            await _handlers.InvokeAsync((handler, offer) => handler.OfferedAsync(offer, cancellationToken), entry, _logger);
        }

        return offered.Count;
    }

    /// <summary>
    /// Ends the offers whose time ran out, giving their places to the next people waiting, ends the waits of dates that
    /// started, and offers what's free to the people still waiting, such as places that freed up while a date's lock was
    /// taken.
    /// </summary>
    /// <param name="take">The most entries of each kind to go through.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many offers ended.</returns>
    public async Task<int> SweepAsync(int take, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var expired = await _entries.ListExpiredOffersAsync(now, take, cancellationToken);

        foreach (var group in expired.GroupBy(entry => entry.ContentItemId, StringComparer.Ordinal))
        {
            await CloseAsync(group.Key, [.. group], BookingWaitlistStatus.Expired, cancellationToken);

            foreach (var entry in group)
            {
                await _handlers.InvokeAsync((handler, ended) => handler.OfferExpiredAsync(ended, cancellationToken), entry, _logger);
            }

            await OfferAsync(group.Key, [.. group.Select(entry => entry.SlotKey).Distinct(StringComparer.Ordinal)], cancellationToken);
        }

        var waiting = await _entries.ListWaitingAsync(take, cancellationToken);

        foreach (var entry in waiting.Where(entry => entry.StartsUtc <= now))
        {
            entry.Status = BookingWaitlistStatus.Expired;
            entry.ClosedUtc = now;

            await _entries.UpdateAsync(entry, cancellationToken);
        }

        foreach (var group in waiting.Where(entry => entry.StartsUtc > now).GroupBy(entry => entry.ContentItemId, StringComparer.Ordinal))
        {
            await OfferAsync(group.Key, [.. group.Select(entry => entry.SlotKey).Distinct(StringComparer.Ordinal)], cancellationToken);
        }

        return expired.Count;
    }

    /// <summary>
    /// Takes someone off a waitlist: places offered to them pass to the next person.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the entry was still waiting or offered places.</returns>
    public async Task<bool> RemoveAsync(BookingWaitlistEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Status is not (BookingWaitlistStatus.Waiting or BookingWaitlistStatus.Offered))
        {
            return false;
        }

        var offered = entry.Status == BookingWaitlistStatus.Offered;

        await CloseAsync(entry.ContentItemId, [entry], BookingWaitlistStatus.Removed, cancellationToken);

        if (offered)
        {
            await OfferAsync(entry.ContentItemId, [entry.SlotKey], cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Returns the offer a booking takes when its places are held: the entry it was booked from, while its offer is open
    /// for the booking's product and dates. Read under the date's lock.
    /// </summary>
    internal async Task<BookingWaitlistEntry> FindOfferAsync(Booking booking, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(booking.WaitlistEntryId) ||
            await _entries.FindByIdAsync(booking.WaitlistEntryId, cancellationToken) is not { Status: BookingWaitlistStatus.Offered } entry ||
            !string.Equals(entry.ContentItemId, booking.ContentItemId, StringComparison.Ordinal) ||
            !booking.SlotKeys.Contains(entry.SlotKey) ||
            entry.OfferExpiresUtc is not { } expires ||
            expires <= _clock.UtcNow)
        {
            return null;
        }

        return entry;
    }

    /// <summary>
    /// Marks an offer as booked, under the date's lock, with the booking taking the people it was for as its attendees.
    /// </summary>
    internal async Task MarkBookedAsync(BookingWaitlistEntry entry, Booking booking, CancellationToken cancellationToken)
    {
        entry.Status = BookingWaitlistStatus.Booked;
        entry.BookingId = booking.ItemId;
        entry.ClosedUtc = _clock.UtcNow;

        if (booking.Attendees is not { Count: > 0 } && entry.Attendees is { Count: > 0 })
        {
            booking.Attendees = [.. entry.Attendees.Select(attendee => new BookingAttendee { Person = attendee.Person, Party = attendee.Party })];
        }

        await _entries.UpdateAsync(entry, cancellationToken);
    }

    /// <summary>
    /// Opens again the offer a booking took when the booking is let go before it's saved, such as when another line of its
    /// order can't be booked, so the places stay the person's until the offer ends.
    /// </summary>
    internal async Task<BookingWaitlistEntry> ReopenOfferAsync(Booking booking, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(booking.WaitlistEntryId) ||
            await _entries.FindByIdAsync(booking.WaitlistEntryId, cancellationToken) is not { Status: BookingWaitlistStatus.Booked } entry ||
            !string.Equals(entry.BookingId, booking.ItemId, StringComparison.Ordinal) ||
            entry.OfferExpiresUtc is not { } expires ||
            expires <= _clock.UtcNow)
        {
            return null;
        }

        entry.Status = BookingWaitlistStatus.Offered;
        entry.BookingId = null;
        entry.ClosedUtc = null;

        await _entries.UpdateAsync(entry, cancellationToken);

        return entry;
    }

    // Closes entries of one product, giving back the places kept for those offered them.
    private async Task CloseAsync(string contentItemId, IReadOnlyList<BookingWaitlistEntry> entries, BookingWaitlistStatus status, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(BookingCapacityService.GetLockKey(contentItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            throw new TimeoutException($"The dates of '{contentItemId}' are being changed elsewhere; try again.");
        }

        await using (locker)
        {
            var now = _clock.UtcNow;
            var offered = entries.Where(entry => entry.Status == BookingWaitlistStatus.Offered).ToList();

            foreach (var slot in await _slots.ListAsync(contentItemId, offered.Select(entry => entry.SlotKey), cancellationToken))
            {
                slot.Offered = Math.Max(0, slot.Offered - offered.Where(entry => string.Equals(entry.SlotKey, slot.SlotKey, StringComparison.Ordinal)).Sum(entry => entry.People));
                slot.ModifiedUtc = now;

                await _slots.UpdateAsync(slot, cancellationToken);
            }

            foreach (var entry in entries)
            {
                entry.Status = status;
                entry.ClosedUtc = now;

                await _entries.UpdateAsync(entry, cancellationToken);
            }

            await _session.FlushAsync(cancellationToken);
        }
    }

    private static bool IsWaitlisted(ContentItem item, out BookingPart part)
        => item.TryGet(out part) && part.Kind == BookingKind.Departure && part.Waitlist;
}
