using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Bookings.Indexes;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Bookings.Services;

public sealed class BookingSlotStore : DocumentCatalog<BookingSlot, BookingSlotIndex>, IBookingSlotStore
{
    // Two checkouts holding the last seats must not overwrite each other's counts.
    protected override bool CheckConcurrency => true;

    public BookingSlotStore(ISession session)
        : base(session)
    {
        CollectionName = BookingsConstants.CollectionName;
    }

    public Task<BookingSlot> FindAsync(string contentItemId, string slotKey, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(contentItemId) || string.IsNullOrEmpty(slotKey)
            ? Task.FromResult<BookingSlot>(null)
            : Session.Query<BookingSlot, BookingSlotIndex>(index => index.ContentItemId == contentItemId && index.SlotKey == slotKey, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BookingSlot>> ListAsync(string contentItemId, IEnumerable<string> slotKeys, CancellationToken cancellationToken = default)
    {
        var keys = slotKeys?.Where(key => !string.IsNullOrEmpty(key)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        if (string.IsNullOrEmpty(contentItemId) || keys.Length == 0)
        {
            return [];
        }

        return [.. await Session.Query<BookingSlot, BookingSlotIndex>(index => index.ContentItemId == contentItemId && index.SlotKey.IsIn(keys), collection: CollectionName).ListAsync(cancellationToken)];
    }

    public async Task<IReadOnlyList<BookingSlot>> ListAsync(string contentItemId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        var query = string.IsNullOrEmpty(contentItemId)
            ? Session.Query<BookingSlot, BookingSlotIndex>(index => index.StartsUtc >= fromUtc && index.StartsUtc < toUtc, collection: CollectionName)
            : Session.Query<BookingSlot, BookingSlotIndex>(index => index.ContentItemId == contentItemId && index.StartsUtc >= fromUtc && index.StartsUtc < toUtc, collection: CollectionName);

        return [.. await query.OrderBy(index => index.StartsUtc).Take(2000).ListAsync(cancellationToken)];
    }
}

public sealed class BookingStore : DocumentCatalog<Booking, BookingIndex>, IBookingStore
{
    // A privacy request reads at most this many bookings for each identifier of the person.
    private const int MaxBookingsPerPerson = 1000;

    private readonly IServiceProvider _serviceProvider;

    private IBookingHandler[] _handlers;

    // The expiry sweep, a payment confirming the booking and a checkout renewing its hold can change the same booking
    // at once: the one that saves second must fail and retry rather than give its seats back or take them twice.
    protected override bool CheckConcurrency => true;

    public BookingStore(ISession session, IServiceProvider serviceProvider)
        : base(session)
    {
        CollectionName = BookingsConstants.CollectionName;
        _serviceProvider = serviceProvider;
    }

    // The handlers are resolved on first use, so a handler may depend on services that depend on this store.
    private IBookingHandler[] Handlers => _handlers ??= [.. _serviceProvider.GetServices<IBookingHandler>()];

    protected override async ValueTask SavingAsync(Booking record)
    {
        var known = record.TryGet<BookingChangeMarker>(out var marker);
        var context = new BookingSavingContext
        {
            Booking = record,

            // A booking saved before its changes were followed has no marker, but it isn't new once it was changed after being made.
            IsNew = !known && record.ModifiedUtc - record.CreatedUtc < TimeSpan.FromSeconds(1),
            PreviousStatus = known ? marker.Status : null,
            PreviousStartsUtc = known ? marker.StartsUtc : null,
            PreviousEndsUtc = known ? marker.EndsUtc : null,
        };

        foreach (var handler in Handlers)
        {
            await handler.SavingAsync(context);
        }

        record.Put(new BookingChangeMarker
        {
            Status = record.Status,
            StartsUtc = record.StartsUtc,
            EndsUtc = record.EndsUtc,
        });
    }

    protected override async ValueTask DeletingAsync(Booking model)
    {
        foreach (var handler in Handlers)
        {
            await handler.DeletingAsync(model);
        }
    }

    public async Task<IReadOnlyList<Booking>> ListForPersonAsync(IEnumerable<string> userIds, IEnumerable<string> emails, CancellationToken cancellationToken = default)
    {
        var users = (userIds ?? []).Where(userId => !string.IsNullOrEmpty(userId)).Distinct(StringComparer.Ordinal).ToArray();
        var addresses = (emails ?? []).Select(BookingIndex.NormalizeEmail).Where(email => email is not null).Distinct(StringComparer.Ordinal).ToArray();
        var found = new Dictionary<string, Booking>(StringComparer.Ordinal);

        // One query per kind of identifier: an "a or b" filter over two optional lists does not translate well to SQL.
        if (users.Length > 0)
        {
            foreach (var booking in await Session.Query<Booking, BookingIndex>(index => index.UserId.IsIn(users), collection: CollectionName)
                .OrderBy(index => index.CreatedUtc)
                .Take(MaxBookingsPerPerson)
                .ListAsync(cancellationToken))
            {
                found.TryAdd(booking.ItemId, booking);
            }
        }

        if (addresses.Length > 0)
        {
            foreach (var booking in await Session.Query<Booking, BookingIndex>(index => index.CustomerEmail.IsIn(addresses), collection: CollectionName)
                .OrderBy(index => index.CreatedUtc)
                .Take(MaxBookingsPerPerson)
                .ListAsync(cancellationToken))
            {
                found.TryAdd(booking.ItemId, booking);
            }
        }

        return [.. found.Values.OrderBy(booking => booking.CreatedUtc)];
    }

    public async Task<IReadOnlyList<Booking>> ListByAttendeeAsync(PartyRef party, int take, CancellationToken cancellationToken = default)
        => party.IsEmpty
            ? []
            : [.. await Session.Query<Booking, BookingAttendeeIndex>(index => index.PartyKind == party.Kind && index.PartyId == party.Id, collection: CollectionName)
                .OrderByDescending(index => index.StartsUtc)
                .Take(Math.Clamp(take, 1, MaxBookingsPerPerson))
                .ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Booking>> ListByOrderAsync(string orderId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(orderId)
            ? []
            : [.. await Session.Query<Booking, BookingIndex>(index => index.OrderId == orderId, collection: CollectionName).ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Booking>> ListHeldByCartAsync(string cartId, string contentItemId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(cartId) || string.IsNullOrEmpty(contentItemId)
            ? []
            : [.. await Session.Query<Booking, BookingIndex>(index => index.CartId == cartId && index.ContentItemId == contentItemId && (index.Status == BookingStatus.Held || index.Status == BookingStatus.Requested), collection: CollectionName).ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Booking>> ListExpiredHoldsAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<Booking, BookingIndex>(index => index.Status == BookingStatus.Held && index.HoldExpiresUtc != null && index.HoldExpiresUtc < utcNow, collection: CollectionName)
            .OrderBy(index => index.HoldExpiresUtc)
            .Take(take)
            .ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Booking>> ListRequestedAsync(int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<Booking, BookingIndex>(index => index.Status == BookingStatus.Requested, collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .Take(take)
            .ListAsync(cancellationToken)];

    public async Task<(int Count, IReadOnlyList<Booking> Bookings)> PageAsync(BookingQuery query, DateTime utcNow, int skip, int take, CancellationToken cancellationToken = default)
    {
        query ??= new BookingQuery();

        var bookings = Session.Query<Booking, BookingIndex>(collection: CollectionName);

        if (query.Status is { } status)
        {
            bookings = bookings.Where(index => index.Status == status);
        }
        else
        {
            // An order that was never paid isn't a booking anyone needs to see.
            bookings = bookings.Where(index => index.Status != BookingStatus.Held && index.Status != BookingStatus.Expired);
        }

        if (!string.IsNullOrEmpty(query.ContentItemId))
        {
            bookings = bookings.Where(index => index.ContentItemId == query.ContentItemId);
        }

        if (query.FromUtc is { } from)
        {
            bookings = bookings.Where(index => index.StartsUtc >= from);
        }

        if (query.ToUtc is { } to)
        {
            bookings = bookings.Where(index => index.StartsUtc < to);
        }

        if (query.Upcoming)
        {
            var today = utcNow.Date;

            bookings = bookings.Where(index => index.StartsUtc >= today);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();

            bookings = bookings.Where(index => index.CustomerName.StartsWith(search) || index.Title.StartsWith(search));
        }

        var count = await bookings.CountAsync(cancellationToken);

        var page = query.Upcoming || query.FromUtc is not null
            ? await bookings.OrderBy(index => index.StartsUtc).ThenBy(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken)
            : await bookings.OrderByDescending(index => index.StartsUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, [.. page]);
    }
}

public sealed class BookingBalanceStore : DocumentCatalog<BookingBalance, BookingBalanceIndex>, IBookingBalanceStore
{
    public BookingBalanceStore(ISession session)
        : base(session)
    {
        CollectionName = BookingsConstants.CollectionName;
    }

    public Task<BookingBalance> FindByOrderAsync(string orderId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(orderId)
            ? Task.FromResult<BookingBalance>(null)
            : Session.Query<BookingBalance, BookingBalanceIndex>(index => index.OrderId == orderId, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BookingBalance>> ListDueAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<BookingBalance, BookingBalanceIndex>(index =>
                index.Status == BookingBalanceStatus.Scheduled && index.DueUtc <= utcNow && (index.NextAttemptUtc == null || index.NextAttemptUtc <= utcNow),
                collection: CollectionName)
            .OrderBy(index => index.DueUtc)
            .Take(take)
            .ListAsync(cancellationToken)];
}

public sealed class BookingWaitlistStore : DocumentCatalog<BookingWaitlistEntry, BookingWaitlistEntryIndex>, IBookingWaitlistStore
{
    // A privacy request, or a date's list, reads at most this many entries.
    private const int MaxEntries = 1000;

    public BookingWaitlistStore(ISession session)
        : base(session)
    {
        CollectionName = BookingsConstants.CollectionName;
    }

    public async Task<IReadOnlyList<BookingWaitlistEntry>> ListOpenAsync(string contentItemId, IEnumerable<string> slotKeys, CancellationToken cancellationToken = default)
    {
        var keys = slotKeys?.Where(key => !string.IsNullOrEmpty(key)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        if (string.IsNullOrEmpty(contentItemId) || keys.Length == 0)
        {
            return [];
        }

        return [.. await Session.Query<BookingWaitlistEntry, BookingWaitlistEntryIndex>(index =>
                index.ContentItemId == contentItemId &&
                index.SlotKey.IsIn(keys) &&
                (index.Status == BookingWaitlistStatus.Waiting || index.Status == BookingWaitlistStatus.Offered),
                collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ThenBy(index => index.Id)
            .Take(MaxEntries)
            .ListAsync(cancellationToken)];
    }

    public async Task<IReadOnlyList<BookingWaitlistEntry>> ListExpiredOffersAsync(DateTime utcNow, int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<BookingWaitlistEntry, BookingWaitlistEntryIndex>(index =>
                index.Status == BookingWaitlistStatus.Offered && index.OfferExpiresUtc != null && index.OfferExpiresUtc < utcNow,
                collection: CollectionName)
            .OrderBy(index => index.OfferExpiresUtc)
            .Take(take)
            .ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<BookingWaitlistEntry>> ListWaitingAsync(int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<BookingWaitlistEntry, BookingWaitlistEntryIndex>(index => index.Status == BookingWaitlistStatus.Waiting, collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ThenBy(index => index.Id)
            .Take(take)
            .ListAsync(cancellationToken)];

    public async Task<IReadOnlyDictionary<string, (int Waiting, int Offered)>> CountOpenAsync(string contentItemId, CancellationToken cancellationToken = default)
    {
        var counts = new Dictionary<string, (int Waiting, int Offered)>(StringComparer.Ordinal);

        if (string.IsNullOrEmpty(contentItemId))
        {
            return counts;
        }

        var open = await Session.QueryIndex<BookingWaitlistEntryIndex>(index =>
                index.ContentItemId == contentItemId &&
                (index.Status == BookingWaitlistStatus.Waiting || index.Status == BookingWaitlistStatus.Offered),
                collection: CollectionName)
            .Take(MaxEntries)
            .ListAsync(cancellationToken);

        foreach (var index in open)
        {
            var (waiting, offered) = counts.GetValueOrDefault(index.SlotKey);

            counts[index.SlotKey] = index.Status == BookingWaitlistStatus.Offered ? (waiting, offered + 1) : (waiting + 1, offered);
        }

        return counts;
    }

    public async Task<(int Count, IReadOnlyList<BookingWaitlistEntry> Entries)> PageAsync(BookingWaitlistQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        query ??= new BookingWaitlistQuery();

        var entries = Session.Query<BookingWaitlistEntry, BookingWaitlistEntryIndex>(collection: CollectionName);

        if (query.Status is { } status)
        {
            entries = entries.Where(index => index.Status == status);
        }
        else
        {
            entries = entries.Where(index => index.Status == BookingWaitlistStatus.Waiting || index.Status == BookingWaitlistStatus.Offered);
        }

        if (!string.IsNullOrEmpty(query.ContentItemId))
        {
            entries = entries.Where(index => index.ContentItemId == query.ContentItemId);
        }

        if (!string.IsNullOrEmpty(query.SlotKey))
        {
            entries = entries.Where(index => index.SlotKey == query.SlotKey);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            var email = search.ToLowerInvariant();

            entries = entries.Where(index => index.CustomerName.StartsWith(search) || index.CustomerEmail.StartsWith(email) || index.Title.StartsWith(search));
        }

        var count = await entries.CountAsync(cancellationToken);
        var page = await entries
            .OrderBy(index => index.StartsUtc)
            .ThenBy(index => index.CreatedUtc)
            .ThenBy(index => index.Id)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (count, [.. page]);
    }

    public async Task<IReadOnlyList<BookingWaitlistEntry>> ListForPersonAsync(IEnumerable<string> userIds, IEnumerable<string> emails, CancellationToken cancellationToken = default)
    {
        var users = (userIds ?? []).Where(userId => !string.IsNullOrEmpty(userId)).Distinct(StringComparer.Ordinal).ToArray();
        var addresses = (emails ?? []).Select(BookingIndex.NormalizeEmail).Where(email => email is not null).Distinct(StringComparer.Ordinal).ToArray();
        var found = new Dictionary<string, BookingWaitlistEntry>(StringComparer.Ordinal);

        if (users.Length > 0)
        {
            foreach (var entry in await Session.Query<BookingWaitlistEntry, BookingWaitlistEntryIndex>(index => index.UserId.IsIn(users), collection: CollectionName)
                .OrderBy(index => index.CreatedUtc)
                .Take(MaxEntries)
                .ListAsync(cancellationToken))
            {
                found.TryAdd(entry.ItemId, entry);
            }
        }

        if (addresses.Length > 0)
        {
            foreach (var entry in await Session.Query<BookingWaitlistEntry, BookingWaitlistEntryIndex>(index => index.CustomerEmail.IsIn(addresses), collection: CollectionName)
                .OrderBy(index => index.CreatedUtc)
                .Take(MaxEntries)
                .ListAsync(cancellationToken))
            {
                found.TryAdd(entry.ItemId, entry);
            }
        }

        return [.. found.Values.OrderBy(entry => entry.CreatedUtc)];
    }
}
