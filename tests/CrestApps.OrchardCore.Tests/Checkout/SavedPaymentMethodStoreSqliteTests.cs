using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Migrations;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Utilities;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The kept payment methods are found by owner and by the provider's reference, so they run through a real YesSql store:
/// a card kept twice must stay one record, and one owner must never see or remove another's card.
/// </summary>
public sealed class SavedPaymentMethodStoreSqliteTests
{
    private static readonly DateTime _now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly PartyRef _user1 = new(PartyKinds.User, "user-1");
    private static readonly PartyRef _user2 = new(PartyKinds.User, "user-2");
    private static readonly PartyRef _account1 = new(PartyKinds.Account, "user-1");

    [Fact]
    public async Task SaveAsync_TheFirstCard_BecomesTheDefault_AndTheSecondDoesNot()
    {
        await RunAsync(async (store, session) =>
        {
            // Act
            var first = await store.SaveAsync(_user1, CreateMethod("pm_1"), "session-1", TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.True(first.IsDefault);
            Assert.False(second.IsDefault);
            Assert.Equal("session-1", first.SourceSessionId);

            var listed = await store.ListAsync(_user1, TestContext.Current.CancellationToken);

            Assert.Equal(["pm_1", "pm_2"], listed.Select(method => method.PaymentMethod.PaymentMethodReference));
        });
    }

    [Fact]
    public async Task SaveAsync_TheSameCardAgain_UpdatesItInsteadOfAddingASecond()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var first = await store.SaveAsync(_user1, CreateMethod("pm_1", expirationYear: 2027), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var again = await store.SaveAsync(_user1, CreateMethod("pm_1", expirationYear: 2031), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(first.ItemId, again.ItemId);

            var only = Assert.Single(await store.ListAsync(_user1, TestContext.Current.CancellationToken));

            Assert.Equal(2031, only.PaymentMethod.ExpirationYear);
        });
    }

    [Fact]
    public async Task Lookups_NeverReachAnotherOwnersCard()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var theirs = await store.SaveAsync(_user2, CreateMethod("pm_theirs"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var found = await store.FindAsync(_user1, theirs.ItemId, TestContext.Current.CancellationToken);
            var removed = await store.RemoveAsync(_user1, theirs.ItemId, TestContext.Current.CancellationToken);
            var madeDefault = await store.SetDefaultAsync(_user1, theirs.ItemId, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Null(found);
            Assert.False(removed);
            Assert.False(madeDefault);
            Assert.Empty(await store.ListAsync(_user1, TestContext.Current.CancellationToken));
            Assert.Single(await store.ListAsync(_user2, TestContext.Current.CancellationToken));
            Assert.NotNull(await store.FindAsync(_user2, theirs.ItemId, TestContext.Current.CancellationToken));
        });
    }

    [Fact]
    public async Task SetDefaultAsync_MovesTheDefaultToTheChosenCard()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var changed = await store.SetDefaultAsync(_user1, second.ItemId, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.True(changed);

            var listed = await store.ListAsync(_user1, TestContext.Current.CancellationToken);

            Assert.Equal(second.ItemId, listed[0].ItemId);
            Assert.Single(listed, method => method.IsDefault);
            Assert.Equal(second.ItemId, (await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken)).ItemId);
        });
    }

    [Fact]
    public async Task RemoveAsync_TheDefaultCard_MakesTheRemainingOneTheDefault()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var first = await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            var second = await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var removed = await store.RemoveAsync(_user1, first.ItemId, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.True(removed);

            var only = Assert.Single(await store.ListAsync(_user1, TestContext.Current.CancellationToken));

            Assert.Equal(second.ItemId, only.ItemId);
            Assert.True(only.IsDefault);
        });
    }

    [Fact]
    public async Task GetDefaultAsync_SkipsAnExpiredDefault()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            await store.SaveAsync(_user1, CreateMethod("pm_expired", expirationYear: 2025), cancellationToken: TestContext.Current.CancellationToken);
            var current = await store.SaveAsync(_user1, CreateMethod("pm_current", expirationYear: 2030), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var chosen = await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(current.ItemId, chosen.ItemId);
        });
    }

    [Fact]
    public async Task RemoveAllAsync_ForgetsOnlyThatOwnersCards()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user1, CreateMethod("pm_2"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user2, CreateMethod("pm_3"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var removed = await store.RemoveAllAsync(_user1, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(2, removed);
            Assert.Empty(await store.ListAsync(_user1, TestContext.Current.CancellationToken));
            Assert.Single(await store.ListAsync(_user2, TestContext.Current.CancellationToken));
        });
    }

    [Fact]
    public async Task MarkChargedAsync_RecordsWhenTheCardWasLastCharged()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange
            var method = await store.SaveAsync(_user1, CreateMethod("pm_1"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            await store.MarkChargedAsync(method.ItemId, _now.AddDays(3), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(_now.AddDays(3), (await store.FindByIdAsync(method.ItemId, TestContext.Current.CancellationToken)).LastChargedUtc);
        });
    }

    [Fact]
    public async Task Lookups_KeepAnAccountsMethodsApartFromAUserWithTheSameId()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: an account whose id happens to equal a user's.
            var accounts = await store.SaveAsync(_account1, CreateMethod("pm_account"), cancellationToken: TestContext.Current.CancellationToken);
            await store.SaveAsync(_user1, CreateMethod("pm_user"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var listed = await store.ListAsync(_account1, TestContext.Current.CancellationToken);
            var foundAsUser = await store.FindAsync(_user1, accounts.ItemId, TestContext.Current.CancellationToken);
            var removedAsUser = await store.RemoveAsync(_user1, accounts.ItemId, TestContext.Current.CancellationToken);

            // Assert
            var only = Assert.Single(listed);
            Assert.Equal("pm_account", only.PaymentMethod.PaymentMethodReference);
            Assert.Equal(_account1, only.Owner);
            Assert.True(only.IsDefault);
            Assert.Null(foundAsUser);
            Assert.False(removedAsUser);
            Assert.Equal("pm_user", (await store.GetDefaultAsync(_user1, TestContext.Current.CancellationToken)).PaymentMethod.PaymentMethodReference);
        });
    }

    [Fact]
    public async Task Lookups_ReadAMethodKeptBeforeOwnersHadAKind_AsAUsers()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: a document as it was stored before owners had a kind.
            var legacy = await SaveLegacyAsync(session, "pm_legacy");

            // Act
            var listed = await store.ListAsync(_user1, TestContext.Current.CancellationToken);
            var asAccount = await store.ListAsync(_account1, TestContext.Current.CancellationToken);
            var again = await store.SaveAsync(_user1, CreateMethod("pm_legacy"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Assert: the user's lookups find it, an account with the same id does not, and keeping it again updates it.
            Assert.Equal(legacy.ItemId, Assert.Single(listed).ItemId);
            Assert.Empty(asAccount);
            Assert.Equal(legacy.ItemId, again.ItemId);
            Assert.Equal(PartyKinds.User, again.OwnerKind);
        });
    }

    [Fact]
    public async Task OwnerBackfill_GivesEveryMethodWithoutAKindTheUserKind_AndCanRunAgain()
    {
        await RunAsync(async (store, session) =>
        {
            // Arrange: more methods than one batch holds, kept before owners had a kind, and one an account kept since.
            for (var i = 0; i < CustomerPaymentMethodOwnerBackfill.BatchSize + 3; i++)
            {
                await SaveLegacyAsync(session, $"pm_{i}");
            }

            await store.SaveAsync(_account1, CreateMethod("pm_account"), cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Act
            var changed = await CustomerPaymentMethodOwnerBackfill.RunAsync(session, TestContext.Current.CancellationToken);
            var changedAgain = await CustomerPaymentMethodOwnerBackfill.RunAsync(session, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(CustomerPaymentMethodOwnerBackfill.BatchSize + 3, changed);
            Assert.Equal(0, changedAgain);
            Assert.Equal(0, await session.QueryIndex<CustomerPaymentMethodIndex>(index => index.OwnerKind == null).CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(CustomerPaymentMethodOwnerBackfill.BatchSize + 3, await session.QueryIndex<CustomerPaymentMethodIndex>(index => index.OwnerKind == PartyKinds.User).CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(_account1, Assert.Single(await store.ListAsync(_account1, TestContext.Current.CancellationToken)).Owner);
        });
    }

    [Fact]
    public async Task UpdateFrom2Async_AddsTheOwnerKindToAnExistingTable()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-saved-cards-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        try
        {
            // Arrange: the table as version 2 created it, without the owner's kind, holding a user's method.
            store.RegisterIndexes([new CustomerPaymentMethodIndexProvider()]);
            await store.InitializeAsync(TestContext.Current.CancellationToken);

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
                var schemaBuilder = new SchemaBuilder(store.Configuration, transaction);
                await schemaBuilder.CreateMapIndexTableAsync<CustomerPaymentMethodIndex>(table => table
                    .Column<string>("ItemId", column => column.WithLength(26))
                    .Column<string>("OwnerId", column => column.WithLength(64))
                    .Column<string>("ProviderKey", column => column.WithLength(64))
                    .Column<string>("PaymentMethodReference", column => column.WithLength(255))
                    .Column<bool>("IsDefault")
                    .Column<DateTime>("CreatedUtc"));

                // Act
                var version = await new CheckoutMigrations { SchemaBuilder = schemaBuilder }.UpdateFrom2Async();
                await transaction.CommitAsync(TestContext.Current.CancellationToken);

                Assert.Equal(3, version);
            }

            // Assert: a method kept now records its owner's kind, and is found by it.
            await using (var session = store.CreateSession())
            {
                var paymentMethods = new SavedPaymentMethodStore(session, new TestClock(_now));
                await paymentMethods.SaveAsync(_account1, CreateMethod("pm_account"), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);

                Assert.Single(await paymentMethods.ListAsync(_account1, TestContext.Current.CancellationToken));
                Assert.Empty(await paymentMethods.ListAsync(_user1, TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    // Saves a method as it was stored before owners had a kind: a user's id and no kind.
    private static async Task<CustomerPaymentMethod> SaveLegacyAsync(ISession session, string reference)
    {
        var method = new CustomerPaymentMethod
        {
            ItemId = global::OrchardCore.IdGenerator.GenerateId(),
            OwnerId = "user-1",
            PaymentMethod = CreateMethod(reference),
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };

        await session.SaveAsync(method, cancellationToken: TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return method;
    }

    private static SavedPaymentMethod CreateMethod(string reference, int expirationYear = 2030)
        => new()
        {
            ProviderKey = "test",
            CustomerReference = "cus_1",
            PaymentMethodReference = reference,
            Brand = "visa",
            Last4 = "4242",
            ExpirationMonth = 12,
            ExpirationYear = expirationYear,
        };

    private static async Task RunAsync(Func<SavedPaymentMethodStore, ISession, Task> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-saved-cards-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            var clock = new TestClock(_now);

            await using var session = store.CreateSession();

            // Each card is kept a moment after the one before, so "newest first" has an order to follow.
            var paymentMethods = new SavedPaymentMethodStore(session, new SteppingClock(clock));

            await test(paymentMethods, session);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    private static async Task<IStore> CreateStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));
        store.RegisterIndexes([new CustomerPaymentMethodIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var schemaBuilder = new SchemaBuilder(store.Configuration, transaction);
        var migration = new CheckoutMigrations { SchemaBuilder = schemaBuilder };
        await migration.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }

    private sealed class SteppingClock : IClock
    {
        private readonly TestClock _clock;
        private int _ticks;

        public SteppingClock(TestClock clock)
            => _clock = clock;

        public DateTime UtcNow
            => _clock.UtcNow.AddSeconds(_ticks++);

        public ITimeZone GetTimeZone(string timeZoneId)
            => _clock.GetTimeZone(timeZoneId);

        public ITimeZone[] GetTimeZones()
            => _clock.GetTimeZones();

        public ITimeZone GetSystemTimeZone()
            => _clock.GetSystemTimeZone();

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
            => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);
    }
}