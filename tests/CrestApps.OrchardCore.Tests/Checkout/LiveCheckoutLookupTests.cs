using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// SEC-C7 / RL-4 (review round 4): attempts had no index by network, so the card-testing protection couldn't find the
/// other live payments of a network it blocked. A checkout's index row now carries a hash of the network its payment was
/// begun from, and the lookup finds the live checkouts of a network or a customer, against a real YesSql store.
/// </summary>
public sealed class LiveCheckoutLookupTests
{
    [Fact]
    public async Task ListsTheLiveCheckoutsOfANetworkOrACustomer_AndNoOthers()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-live-checkouts-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            await using (var session = store.CreateSession())
            {
                await session.SaveAsync(Checkout("from-network", "203.0.113.7", CheckoutSessionStatus.AwaitingProvider), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("from-network-paying", "203.0.113.7", CheckoutSessionStatus.PaymentPending), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("from-network-done", "203.0.113.7", CheckoutSessionStatus.Completed), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("elsewhere", "198.51.100.9", CheckoutSessionStatus.Pending), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("customer-elsewhere", "198.51.100.10", CheckoutSessionStatus.Pending, ownerId: "customer-1"), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("behind-proxy", "203.0.113.7", CheckoutSessionStatus.Pending, networkIsProxy: true), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("agent-buyer", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-1"), CheckoutSessionStatus.AwaitingProvider), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("agent-buyer-again", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-1"), CheckoutSessionStatus.Pending), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("same-platform", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-2"), CheckoutSessionStatus.Pending), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var reader = store.CreateSession();
            var lookup = CreateLookup(reader);

            // Act
            var ofNetwork = await lookup.ListLiveSessionIdsAsync("203.0.113.7", ownerId: null, limit: 20, TestContext.Current.CancellationToken);
            var ofBoth = await lookup.ListLiveSessionIdsAsync("203.0.113.7", "customer-1", limit: 20, TestContext.Current.CancellationToken);
            var bounded = await lookup.ListLiveSessionIdsAsync("203.0.113.7", "customer-1", limit: 1, TestContext.Current.CancellationToken);
            var ofBuyer = await lookup.ListLiveSessionIdsAsync(ClientNetworkKey.ForAgentBuyer("platform-1", "chk-1"), ownerId: null, limit: 20, TestContext.Current.CancellationToken);

            // Assert: a completed checkout, another network's and a shared proxy's (never blocked as a network) are left out.
            Assert.Equal(["from-network", "from-network-paying"], ofNetwork.Order(StringComparer.Ordinal));
            Assert.Equal(["customer-elsewhere", "from-network", "from-network-paying"], ofBoth.Order(StringComparer.Ordinal));
            Assert.Single(bounded);

            // One agent buyer's checkouts, and no other buyer's of the same platform.
            Assert.Equal(["agent-buyer", "agent-buyer-again"], ofBuyer.Order(StringComparer.Ordinal));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    /// <summary>
    /// Issue 1798: a business account's budget asks which checkouts of its held orders ended. There can be more of them than
    /// a database takes as parameters of one query.
    /// </summary>
    [Fact]
    public async Task ListsWhichCheckoutsEndedWithoutCompleting_HoweverManyAreAsked()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-ended-checkouts-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            // Arrange
            await using (var session = store.CreateSession())
            {
                foreach (var status in Enum.GetValues<CheckoutSessionStatus>())
                {
                    await session.SaveAsync(Checkout(status.ToString(), "203.0.113.7", status), cancellationToken: TestContext.Current.CancellationToken);
                }

                await session.SaveAsync(Checkout("not-asked", "203.0.113.7", CheckoutSessionStatus.Expired), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var reader = store.CreateSession();
            var lookup = CreateLookup(reader);
            var asked = Enumerable.Range(0, 1200).Select(i => "unknown-" + i).Concat(Enum.GetNames<CheckoutSessionStatus>()).Concat([null, string.Empty]);

            // Act
            var ended = await lookup.ListEndedSessionIdsAsync(asked, TestContext.Current.CancellationToken);
            var none = await lookup.ListEndedSessionIdsAsync([], TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(["Canceled", "Expired", "Failed"], ended.Order(StringComparer.Ordinal));
            Assert.Empty(none);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    /// <summary>
    /// Asking whether a payment may still take the money cancels nothing, however old it is.
    /// </summary>
    [Fact]
    public async Task APayment_MayStillTakeTheMoney_UntilItOrItsCheckoutEnded()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-held-checkouts-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            // Arrange: a checkout for each state of a payment that began hours ago, and an expired one with a payment left open.
            var attempts = new InMemoryPaymentAttemptStore();

            await using (var session = store.CreateSession())
            {
                foreach (var state in Enum.GetNames<PaymentAttemptState>())
                {
                    await session.SaveAsync(Checkout(state, "203.0.113.7", CheckoutSessionStatus.Pending), cancellationToken: TestContext.Current.CancellationToken);
                    await attempts.CreateAsync(new PaymentAttempt { SessionId = state, State = Enum.Parse<PaymentAttemptState>(state) }, TestContext.Current.CancellationToken);
                }

                await session.SaveAsync(Checkout("expired", "203.0.113.7", CheckoutSessionStatus.Expired), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("nothing-begun", "203.0.113.7", CheckoutSessionStatus.Pending), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await attempts.CreateAsync(new PaymentAttempt { SessionId = "expired", State = PaymentAttemptState.Pending }, TestContext.Current.CancellationToken);

            await using var reader = store.CreateSession();
            var lookup = CreateLookup(reader, attempts);
            var may = new List<string>();

            // Act
            foreach (var sessionId in Enum.GetNames<PaymentAttemptState>().Concat(["expired", "nothing-begun", "unknown", null]))
            {
                if (await lookup.MayStillTakeMoneyAsync(new CheckoutPaymentHold { SessionId = sessionId, HeldUtc = DateTime.UtcNow.AddHours(-3) }, TestContext.Current.CancellationToken))
                {
                    may.Add(sessionId);
                }
            }

            var justBegun = await lookup.MayStillTakeMoneyAsync(new CheckoutPaymentHold { SessionId = "nothing-begun", HeldUtc = DateTime.UtcNow }, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(["Created", "Pending", "Succeeded"], may);
            Assert.True(justBegun);
            Assert.False(await lookup.MayStillTakeMoneyAsync(null, TestContext.Current.CancellationToken));
            Assert.Null(await lookup.FindOwnerIdAsync(null, TestContext.Current.CancellationToken));
            Assert.Null(await lookup.FindOwnerIdAsync("gone", TestContext.Current.CancellationToken));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    [Fact]
    public void TheIndex_NeverHoldsTheAddress()
    {
        var hash = CheckoutSessionIndexProvider.HashNetwork("203.0.113.7");

        Assert.Equal(CheckoutSessionIndexProvider.NetworkHashLength, hash.Length);
        Assert.DoesNotContain("203.0.113", hash, StringComparison.Ordinal);
        Assert.Null(CheckoutSessionIndexProvider.HashNetwork(null));
    }

    private static LiveCheckoutLookup CreateLookup(ISession session, IPaymentAttemptStore attempts = null)
        => new(session, attempts ?? new InMemoryPaymentAttemptStore(), new LocalLock(NullLogger<LocalLock>.Instance), new Clock());

    private static CheckoutSession Checkout(string sessionId, string network, CheckoutSessionStatus status, string ownerId = null, bool networkIsProxy = false)
    {
        var session = new CheckoutSession
        {
            SessionId = sessionId,
            OwnerId = ownerId,
            Status = status,
            Currency = "USD",
            CreatedUtc = DateTime.UtcNow,
            ModifiedUtc = DateTime.UtcNow,
        };

        session.Put(new CheckoutClientInfo { NetworkKey = network, NetworkIsProxy = networkIsProxy });

        return session;
    }

    private static async Task<IStore> CreateStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));
        store.RegisterIndexes([new CheckoutSessionIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var migration = CheckoutMigrationTestHelper.Create(new SchemaBuilder(store.Configuration, transaction));

        // The upgrade step after a fresh install finds the column and the index there already, and changes nothing.
        Assert.Equal(4, await migration.CreateAsync());
        Assert.Equal(4, await migration.UpdateFrom3Async());
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }
}
