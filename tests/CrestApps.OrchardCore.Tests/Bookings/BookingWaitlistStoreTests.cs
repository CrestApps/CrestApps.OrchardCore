using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Indexes;
using CrestApps.OrchardCore.Bookings.Migrations;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// The waitlist and the attendees are found through the index tables the migration adds: a date's open entries in the
/// order people joined, the offers that ended, the counts the Dates page shows, the bookings a party attends, and a
/// person's entries for a privacy request.
/// </summary>
public sealed class BookingWaitlistStoreTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-booking-waitlist-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes(
            [new BookingSlotIndexProvider(), new BookingIndexProvider(), new BookingBalanceIndexProvider(), new BookingWaitlistEntryIndexProvider(), new BookingAttendeeIndexProvider()],
            BookingsConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(BookingsConstants.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await new BookingMigrations(Mock.Of<IContentDefinitionManager>(), _store) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();

        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ADatesOpenEntries_AreListedInTheOrderPeopleJoined_AndCounted()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var session = _store.CreateSession())
        {
            var store = new BookingWaitlistStore(session);

            await store.CreateAsync(Entry("late", "2026-07-06", BookingWaitlistStatus.Waiting, minutes: 30), cancellationToken);
            await store.CreateAsync(Entry("early", "2026-07-06", BookingWaitlistStatus.Offered, minutes: 10, expires: new DateTime(2026, 6, 2, 0, 0, 0, DateTimeKind.Utc)), cancellationToken);
            await store.CreateAsync(Entry("booked", "2026-07-06", BookingWaitlistStatus.Booked, minutes: 5), cancellationToken);
            await store.CreateAsync(Entry("other-date", "2026-07-13", BookingWaitlistStatus.Waiting, minutes: 1), cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Act
        await using (var session = _store.CreateSession())
        {
            var store = new BookingWaitlistStore(session);
            var open = await store.ListOpenAsync("camp", ["2026-07-06"], cancellationToken);
            var counts = await store.CountOpenAsync("camp", cancellationToken);
            var expired = await store.ListExpiredOffersAsync(new DateTime(2026, 6, 3, 0, 0, 0, DateTimeKind.Utc), 10, cancellationToken);
            var (count, page) = await store.PageAsync(new BookingWaitlistQuery { Search = "ANN" }, 0, 10, cancellationToken);

            // Assert
            Assert.Equal(["early", "late"], open.Select(entry => entry.ItemId));
            Assert.Equal((1, 1), counts["2026-07-06"]);
            Assert.Equal((1, 0), counts["2026-07-13"]);
            Assert.Equal("early", Assert.Single(expired).ItemId);

            // Without a status, the list shows who is waiting or offered places; an e-mail is found typed in any case.
            Assert.Equal(3, count);
            Assert.DoesNotContain(page, entry => entry.ItemId == "booked");
        }
    }

    [Fact]
    public async Task TheBookingsAPartyAttends_AreFoundByTheParty()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var child = new PartyRef(PartyKinds.Contact, "child-1");

        await using (var session = _store.CreateSession())
        {
            var store = new BookingStore(session, new ServiceCollection().BuildServiceProvider());

            await store.CreateAsync(Booking("week-1", new DateTime(2026, 7, 6, 7, 0, 0, DateTimeKind.Utc), child, new PartyRef(PartyKinds.Contact, "child-2")), cancellationToken);
            await store.CreateAsync(Booking("week-2", new DateTime(2026, 7, 13, 7, 0, 0, DateTimeKind.Utc), child), cancellationToken);
            await store.CreateAsync(Booking("someone-else", new DateTime(2026, 7, 20, 7, 0, 0, DateTimeKind.Utc), new PartyRef(PartyKinds.User, "child-1")), cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Act
        await using (var session = _store.CreateSession())
        {
            var store = new BookingStore(session, new ServiceCollection().BuildServiceProvider());
            var attended = await store.ListByAttendeeAsync(child, 10, cancellationToken);

            // Assert: the latest first; a party of another kind with the same id is someone else.
            Assert.Equal(["week-2", "week-1"], attended.Select(booking => booking.ItemId));
        }
    }

    [Fact]
    public async Task APersonsEntries_AreExported_AndErasingTakesThemOffTheList()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var session = _store.CreateSession())
        {
            var store = new BookingWaitlistStore(session);

            await store.CreateAsync(Entry("ann", "2026-07-06", BookingWaitlistStatus.Waiting, minutes: 1), cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Act
        var export = new PersonalDataExport();

        await using (var session = _store.CreateSession())
        {
            var contributor = new BookingPersonalDataContributor(new BookingStore(session, new ServiceCollection().BuildServiceProvider()), new BookingBalanceStore(session), new BookingWaitlistStore(session));
            var subject = new PersonalDataSubject(userId: null, email: "Ann@Example.com");

            await contributor.ExportAsync(new PersonalDataExportContext(subject, export), cancellationToken);
            await contributor.AnonymizeAsync(new PersonalDataAnonymizeContext(subject, null, new PersonalDataAnonymizeResult()), cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Assert
        Assert.Single(export.Records, record => record.Kind == BookingPersonalDataContributor.WaitlistKind && record.Id == "ann");

        await using (var session = _store.CreateSession())
        {
            var entry = await new BookingWaitlistStore(session).FindByIdAsync("ann", cancellationToken);

            Assert.Null(entry.CustomerEmail);
            Assert.Equal(BookingWaitlistStatus.Removed, entry.Status);
        }
    }

    private static BookingWaitlistEntry Entry(string id, string slotKey, BookingWaitlistStatus status, int minutes, DateTime? expires = null)
        => new()
        {
            ItemId = id,
            ContentItemId = "camp",
            Title = "Summer camp",
            SlotKey = slotKey,
            StartsUtc = new DateTime(2026, 7, 6, 7, 0, 0, DateTimeKind.Utc),
            People = 1,
            CustomerName = "Ann Lee",
            CustomerEmail = "ann@example.com",
            Status = status,
            CreatedUtc = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(minutes),
            OfferExpiresUtc = expires,
        };

    private static Booking Booking(string id, DateTime startsUtc, params PartyRef[] attendees)
        => new()
        {
            ItemId = id,
            OrderId = "order-" + id,
            ContentItemId = "camp",
            Title = "Summer camp",
            StartsUtc = startsUtc,
            CreatedUtc = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc),
            Status = BookingStatus.Confirmed,
            People = attendees.Length,
            Attendees = [.. attendees.Select((party, person) => new BookingAttendee { Person = person, Party = party })],
        };
}
