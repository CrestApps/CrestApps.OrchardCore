using CrestApps.OrchardCore.Memberships;
using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Migrations;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Services;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Memberships;

/// <summary>
/// The memberships and check-in stores on a real SQLite store, built by the migrations: a card finds its membership
/// whoever's card it is, a user finds the memberships they are one of the people of, renewal reminders come due, and
/// the admin search finds a membership by card.
/// </summary>
public sealed class MembershipStoreSqliteTests : IAsyncLifetime
{
    private static readonly DateTime _start = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"membership-store-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new MembershipIndexProvider(), new MembershipPersonIndexProvider()], MembershipsConstants.CollectionName);
        _store.RegisterIndexes([new MembershipVisitIndexProvider()], MembershipsConstants.VisitsCollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(MembershipsConstants.CollectionName, cancellationToken);
        await _store.InitializeCollectionAsync(MembershipsConstants.VisitsCollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        Assert.Equal(2, await new MembershipMigrations(Mock.Of<IContentDefinitionManager>(), _store) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync());

        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ACard_FindsItsMembership_AndAUser_FindsTheMembershipsTheyAreIn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await SaveAsync(Family());

        await using var session = _store.CreateSession();
        var store = new MembershipStore(session);

        Assert.Equal("family-1", (await store.FindByCardAsync("AAAAABBBBB", cancellationToken))?.ItemId);
        Assert.Equal("family-1", (await store.FindByCardAsync("CCCCCDDDDD", cancellationToken))?.ItemId);
        Assert.Null(await store.FindByCardAsync("EEEEEFFFFF", cancellationToken));
        Assert.Equal(["family-1"], (await store.ListByPersonAsync("partner", cancellationToken)).Select(membership => membership.ItemId));
        Assert.Equal(["family-1"], (await store.ListByPersonAsync("ann", cancellationToken)).Select(membership => membership.ItemId));
        Assert.Empty(await store.ListByUserAsync("partner", cancellationToken));

        // The admin search finds a membership by any of its people's cards, typed as read out.
        var (count, found) = await store.PageAsync("ccccc ddddd", status: null, 0, 10, cancellationToken);

        Assert.Equal(1, count);
        Assert.Equal("family-1", Assert.Single(found).ItemId);
    }

    [Fact]
    public async Task RenewalReminders_ComeDueTheirDaysBeforeTheEnd_AndOnlyOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var membership = Family();

        await SaveAsync(membership);

        await using (var session = _store.CreateSession())
        {
            var store = new MembershipStore(session);

            Assert.Empty(await store.ListRenewalDueAsync(_start.AddDays(20), 10, cancellationToken));
            Assert.Equal(["family-1"], (await store.ListRenewalDueAsync(_start.AddDays(24), 10, cancellationToken)).Select(entry => entry.ItemId));
        }

        membership.ReminderSentUtc = _start.AddDays(24);
        await SaveAsync(membership);

        await using (var session = _store.CreateSession())
        {
            Assert.Empty(await new MembershipStore(session).ListRenewalDueAsync(_start.AddDays(25), 10, cancellationToken));
        }
    }

    [Fact]
    public async Task Visits_AreFoundByCardSinceADay_AndByMembershipNewestFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var session = _store.CreateSession())
        {
            var visits = new MembershipVisitStore(session);

            await visits.CreateAsync(new MembershipVisit { ItemId = "visit-1", MembershipId = "family-1", CardNumber = "AAAAABBBBB", CheckedInUtc = _start }, cancellationToken);
            await visits.CreateAsync(new MembershipVisit { ItemId = "visit-2", MembershipId = "family-1", CardNumber = "CCCCCDDDDD", CheckedInUtc = _start.AddDays(1) }, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var visits = new MembershipVisitStore(session);

            Assert.Equal("visit-1", (await visits.FindLatestByCardAsync("AAAAABBBBB", _start.Date, cancellationToken))?.ItemId);
            Assert.Null(await visits.FindLatestByCardAsync("AAAAABBBBB", _start.AddHours(1), cancellationToken));
            Assert.Equal(["visit-2", "visit-1"], (await visits.ListByMembershipAsync("family-1", 10, cancellationToken)).Select(visit => visit.ItemId));
        }
    }

    private static Membership Family()
        => new()
        {
            ItemId = "family-1",
            UserId = "ann",
            UserName = "ann",
            ContentItemId = "family",
            Title = "Family membership",
            Status = MembershipStatus.Active,
            StartsUtc = _start,
            EndsUtc = _start.AddDays(30),
            ReminderDays = 7,
            CreatedUtc = _start,
            CardNumber = "AAAAABBBBB",
            MaxPeople = 3,
            Members =
            [
                new MembershipMember { MemberId = "m1", Name = "Alex", Party = new PartyRef(PartyKinds.User, "partner"), CardNumber = "CCCCCDDDDD", AddedUtc = _start },
            ],
        };

    private async Task SaveAsync(Membership membership)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var session = _store.CreateSession();
        var store = new MembershipStore(session);

        if (await store.FindByIdAsync(membership.ItemId, cancellationToken) is { } existing)
        {
            existing.ReminderSentUtc = membership.ReminderSentUtc;
            await store.UpdateAsync(existing, cancellationToken);
        }
        else
        {
            await store.CreateAsync(membership, cancellationToken);
        }

        await session.SaveChangesAsync(cancellationToken);
    }
}
