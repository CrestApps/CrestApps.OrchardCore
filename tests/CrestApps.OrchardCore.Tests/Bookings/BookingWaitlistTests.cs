using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// A full departure date keeps a waitlist: places that free up are offered to the first person waiting, kept for them
/// alone until the offer ends, booked from the offer, and passed to the next person when it ends unbooked.
/// </summary>
public sealed class BookingWaitlistTests
{
    private readonly List<BookingSlot> _slots = [];
    private readonly List<BookingWaitlistEntry> _entries = [];
    private readonly List<BookingWaitlistEntry> _offered = [];
    private readonly ContentItem _camp = new() { ContentItemId = "camp", DisplayText = "Summer camp" };

    private DateTime _now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    public BookingWaitlistTests()
    {
        _camp.Weld(new BookingPart { Kind = BookingKind.Departure, Capacity = 2, Waitlist = true, WaitlistOfferHours = 24 });
        _slots.Add(new BookingSlot { ItemId = "s1", ContentItemId = "camp", SlotKey = "2026-07-06", StartsUtc = new DateTime(2026, 7, 6, 7, 0, 0, DateTimeKind.Utc), Capacity = 2, Sold = 2 });
    }

    [Fact]
    public async Task ACanceledPlace_IsOfferedToTheFirstPersonWaiting_AndKeptForThemAlone()
    {
        // Arrange
        var (waitlist, capacity) = Create();
        var first = await JoinAsync(waitlist, "ann@example.com", people: 1);
        var second = await JoinAsync(waitlist, "bob@example.com", people: 1);

        // Act: a paid booking of one place is canceled.
        await capacity.ReleaseAsync(Booking(seats: 1), sold: true, TestContext.Current.CancellationToken);

        // Assert: the place is kept for the first person, and nobody else can book it.
        Assert.Equal(BookingWaitlistStatus.Offered, first.Status);
        Assert.Equal(_now.AddHours(24), first.OfferExpiresUtc);
        Assert.Equal(BookingWaitlistStatus.Waiting, second.Status);
        Assert.Equal((1, 1, 0), (_slots[0].Sold, _slots[0].Offered, _slots[0].Remaining));
        Assert.Same(first, Assert.Single(_offered));
        Assert.False(await capacity.HoldAsync(Booking(seats: 1), Part(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ThePersonOffered_BooksThePlaceKeptForThem_WithWhoItIsFor()
    {
        // Arrange
        var (waitlist, capacity) = Create();
        var child = new PartyRef(PartyKinds.Contact, "child-1");
        var (_, entry) = await waitlist.JoinAsync(_camp, "2026-07-06", 1, "Ann", "ann@example.com", userId: "parent", [child], TestContext.Current.CancellationToken);

        await capacity.ReleaseAsync(Booking(seats: 1), sold: true, TestContext.Current.CancellationToken);

        var booking = Booking(seats: 1);

        booking.WaitlistEntryId = entry.ItemId;

        // Act
        var held = await capacity.HoldAsync(booking, Part(), TestContext.Current.CancellationToken);

        // Assert: the offer became the hold, and the booking attends the child the place was for.
        Assert.True(held);
        Assert.Equal((1, 0, 1), (_slots[0].Held, _slots[0].Offered, _slots[0].Sold));
        Assert.Equal(BookingWaitlistStatus.Booked, entry.Status);
        Assert.Equal(booking.ItemId, entry.BookingId);
        Assert.Equal(child, Assert.Single(booking.Attendees).Party);
    }

    [Fact]
    public async Task AnOfferThatEnds_PassesThePlacesToTheNextPerson()
    {
        // Arrange
        var (waitlist, capacity) = Create();
        var first = await JoinAsync(waitlist, "ann@example.com", people: 1);
        var second = await JoinAsync(waitlist, "bob@example.com", people: 1);

        await capacity.ReleaseAsync(Booking(seats: 1), sold: true, TestContext.Current.CancellationToken);

        // Act: a day and a minute later.
        _now = _now.AddHours(24).AddMinutes(1);

        var ended = await waitlist.SweepAsync(50, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, ended);
        Assert.Equal(BookingWaitlistStatus.Expired, first.Status);
        Assert.Equal(BookingWaitlistStatus.Offered, second.Status);
        Assert.Equal(1, _slots[0].Offered);
    }

    [Fact]
    public async Task APartyThatDoesntFitYet_KeepsItsPlaceInLine()
    {
        // Arrange
        var (waitlist, capacity) = Create();
        var family = await JoinAsync(waitlist, "ann@example.com", people: 2);
        var single = await JoinAsync(waitlist, "bob@example.com", people: 1);

        // Act: one place frees, then a second.
        await capacity.ReleaseAsync(Booking(seats: 1), sold: true, TestContext.Current.CancellationToken);

        var afterOne = (family.Status, single.Status);

        await capacity.ReleaseAsync(Booking(seats: 1), sold: true, TestContext.Current.CancellationToken);

        // Assert: nobody jumps the family; once two are free, they are offered both.
        Assert.Equal((BookingWaitlistStatus.Waiting, BookingWaitlistStatus.Waiting), afterOne);
        Assert.Equal(BookingWaitlistStatus.Offered, family.Status);
        Assert.Equal(BookingWaitlistStatus.Waiting, single.Status);
        Assert.Equal(2, _slots[0].Offered);
    }

    [Fact]
    public async Task JoiningIsOnlyForAFullDate_AndOncePerPerson()
    {
        // Arrange
        var (waitlist, _) = Create();

        // Act
        var joined = await waitlist.JoinAsync(_camp, "2026-07-06", 1, "Ann", "ann@example.com", null, null, TestContext.Current.CancellationToken);
        var again = await waitlist.JoinAsync(_camp, "2026-07-06", 1, "Ann", "ANN@example.com", null, null, TestContext.Current.CancellationToken);

        _slots[0].Sold = 1;

        var notFull = await waitlist.JoinAsync(_camp, "2026-07-06", 1, "Bob", "bob@example.com", null, null, TestContext.Current.CancellationToken);
        var noDate = await waitlist.JoinAsync(_camp, "2026-07-07", 1, "Bob", "bob@example.com", null, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(BookingWaitlistJoinResult.Joined, joined.Result);
        Assert.Equal(BookingWaitlistJoinResult.AlreadyWaiting, again.Result);
        Assert.Equal(BookingWaitlistJoinResult.NotFull, notFull.Result);
        Assert.Equal(BookingWaitlistJoinResult.NoSuchDate, noDate.Result);
        Assert.Single(_entries);
    }

    [Fact]
    public async Task RemovingSomeoneOffered_PassesTheirPlacesOn()
    {
        // Arrange
        var (waitlist, capacity) = Create();
        var first = await JoinAsync(waitlist, "ann@example.com", people: 1);
        var second = await JoinAsync(waitlist, "bob@example.com", people: 1);

        await capacity.ReleaseAsync(Booking(seats: 1), sold: true, TestContext.Current.CancellationToken);

        // Act
        Assert.True(await waitlist.RemoveAsync(first, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(BookingWaitlistStatus.Removed, first.Status);
        Assert.Equal(BookingWaitlistStatus.Offered, second.Status);
        Assert.Equal(1, _slots[0].Offered);
    }

    [Fact]
    public async Task ACartLineFromTheOffer_CanBuyThePlacesKeptForIt()
    {
        // Arrange
        var (waitlist, capacity) = Create();
        var entry = await JoinAsync(waitlist, "ann@example.com", people: 1);

        await capacity.ReleaseAsync(Booking(seats: 1), sold: true, TestContext.Current.CancellationToken);

        var handler = new BookingCartLineHandler(capacity, new BookingPricing([], Mock.Of<Microsoft.AspNetCore.Http.IHttpContextAccessor>()), new PassThroughStringLocalizer<BookingCartLineHandler>());
        var fromOffer = Evaluate(entry.ItemId);
        var other = Evaluate(offer: null);

        // Act
        await handler.EvaluateAsync(fromOffer, TestContext.Current.CancellationToken);
        await handler.EvaluateAsync(other, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(fromOffer.Problem);
        Assert.Equal(1, fromOffer.MaxQuantity);
        Assert.NotNull(other.Problem);
        Assert.Equal(0, other.MaxQuantity);
    }

    private CartLineEvaluateContext Evaluate(string offer)
    {
        var details = new Dictionary<string, string> { [BookingsConstants.Details.Date] = "2026-07-06" };

        if (offer is not null)
        {
            details[BookingsConstants.Details.Offer] = offer;
        }

        return new CartLineEvaluateContext
        {
            ContentItem = _camp,
            Title = _camp.DisplayText,
            Quantity = 1,
            UnitPrice = 100m,
            MaxQuantity = 99,
            Line = new CartLine { ContentItemId = "camp", Quantity = 1, Details = details },
        };
    }

    private async Task<BookingWaitlistEntry> JoinAsync(BookingWaitlistService waitlist, string email, int people)
    {
        var (result, entry) = await waitlist.JoinAsync(_camp, "2026-07-06", people, email, email, null, null, TestContext.Current.CancellationToken);

        Assert.Equal(BookingWaitlistJoinResult.Joined, result);

        // Entries joined in the same instant keep the order they joined in.
        _now = _now.AddSeconds(1);

        return entry;
    }

    private BookingPart Part()
        => _camp.GetOrCreate<BookingPart>();

    private static Booking Booking(int seats)
        => new() { ItemId = Guid.NewGuid().ToString("N"), ContentItemId = "camp", SlotKeys = ["2026-07-06"], Seats = seats };

    private (BookingWaitlistService Waitlist, BookingCapacityService Capacity) Create()
    {
        var slots = new Mock<IBookingSlotStore>();

        slots.Setup(store => store.FindAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string contentItemId, string key, CancellationToken _) => _slots.FirstOrDefault(slot => slot.ContentItemId == contentItemId && slot.SlotKey == key));
        slots.Setup(store => store.ListAsync(It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string contentItemId, IEnumerable<string> keys, CancellationToken _) => [.. _slots.Where(slot => slot.ContentItemId == contentItemId && keys.Contains(slot.SlotKey))]);
        slots.Setup(store => store.UpdateAsync(It.IsAny<BookingSlot>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        var entries = new Mock<IBookingWaitlistStore>();

        entries.Setup(store => store.CreateAsync(It.IsAny<BookingWaitlistEntry>(), It.IsAny<CancellationToken>()))
            .Callback((BookingWaitlistEntry entry, CancellationToken _) => _entries.Add(entry))
            .Returns(ValueTask.CompletedTask);
        entries.Setup(store => store.UpdateAsync(It.IsAny<BookingWaitlistEntry>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);
        entries.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _entries.FirstOrDefault(entry => entry.ItemId == id));
        entries.Setup(store => store.ListOpenAsync(It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string contentItemId, IEnumerable<string> keys, CancellationToken _) => [.. _entries
                .Where(entry => entry.ContentItemId == contentItemId && keys.Contains(entry.SlotKey) && entry.Status is BookingWaitlistStatus.Waiting or BookingWaitlistStatus.Offered)
                .OrderBy(entry => entry.CreatedUtc)]);
        entries.Setup(store => store.ListExpiredOffersAsync(It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DateTime now, int take, CancellationToken _) => [.. _entries.Where(entry => entry.Status == BookingWaitlistStatus.Offered && entry.OfferExpiresUtc < now).Take(take)]);
        entries.Setup(store => store.ListWaitingAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int take, CancellationToken _) => [.. _entries.Where(entry => entry.Status == BookingWaitlistStatus.Waiting).OrderBy(entry => entry.CreatedUtc).Take(take)]);

        var contentManager = new Mock<IContentManager>();

        contentManager.Setup(manager => manager.GetAsync("camp", It.IsAny<VersionOptions>())).ReturnsAsync(_camp);

        var locks = new Mock<IDistributedLock>();

        locks.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((new NoopLocker(), true));

        var clock = new Mock<IClock>();

        clock.Setup(c => c.UtcNow).Returns(() => _now);

        var handler = new Mock<IBookingWaitlistHandler>();

        handler.Setup(h => h.OfferedAsync(It.IsAny<BookingWaitlistEntry>(), It.IsAny<CancellationToken>()))
            .Callback((BookingWaitlistEntry entry, CancellationToken _) => _offered.Add(entry))
            .Returns(Task.CompletedTask);

        var bookings = new Mock<IBookingStore>();

        bookings.Setup(store => store.ListHeldByCartAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var waitlist = new BookingWaitlistService(entries.Object, slots.Object, contentManager.Object, Mock.Of<ISession>(), locks.Object, clock.Object, NullLogger<BookingWaitlistService>.Instance, [handler.Object]);

        var site = new Mock<ISite>();
        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var capacity = new BookingCapacityService(slots.Object, bookings.Object, Mock.Of<ISession>(), locks.Object, siteService.Object, clock.Object, NullLogger<BookingCapacityService>.Instance, waitlist: waitlist);

        return (waitlist, capacity);
    }

    private sealed class NoopLocker : ILocker
    {
        public void Dispose()
        {
        }

        public ValueTask DisposeAsync()
            => ValueTask.CompletedTask;
    }
}
