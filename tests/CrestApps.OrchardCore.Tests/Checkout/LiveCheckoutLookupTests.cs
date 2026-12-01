using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Tests.Utilities;
using OrchardCore.Entities;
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
                await session.SaveAsync(Checkout("agent-buyer-1", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-1"), CheckoutSessionStatus.AwaitingProvider), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("agent-buyer-2", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-2"), CheckoutSessionStatus.Pending), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("agent-buyer-done", ClientNetworkKey.ForAgentBuyer("platform-1", "chk-3"), CheckoutSessionStatus.Completed), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Checkout("other-platform", ClientNetworkKey.ForAgentBuyer("platform-2", "chk-1"), CheckoutSessionStatus.Pending), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var reader = store.CreateSession();
            var lookup = new LiveCheckoutLookup(reader);

            // Act
            var ofNetwork = await lookup.ListLiveSessionIdsAsync("203.0.113.7", ownerId: null, agentPlatformKey: null, limit: 20, TestContext.Current.CancellationToken);
            var ofBoth = await lookup.ListLiveSessionIdsAsync("203.0.113.7", "customer-1", agentPlatformKey: null, limit: 20, TestContext.Current.CancellationToken);
            var bounded = await lookup.ListLiveSessionIdsAsync("203.0.113.7", "customer-1", agentPlatformKey: null, limit: 1, TestContext.Current.CancellationToken);
            var ofPlatform = await lookup.ListLiveSessionIdsAsync(networkKey: null, ownerId: null, ClientNetworkKey.ForAgentPlatform("platform-1"), limit: 20, TestContext.Current.CancellationToken);

            // Assert: a completed checkout, another network's and a shared proxy's (never blocked as a network) are left out.
            Assert.Equal(["from-network", "from-network-paying"], ofNetwork.Order(StringComparer.Ordinal));
            Assert.Equal(["customer-elsewhere", "from-network", "from-network-paying"], ofBoth.Order(StringComparer.Ordinal));
            Assert.Single(bounded);

            // Round 5: every live checkout of a platform's buyers, and no other platform's.
            Assert.Equal(["agent-buyer-1", "agent-buyer-2"], ofPlatform.Order(StringComparer.Ordinal));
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
        var migration = new CrestApps.OrchardCore.Checkout.Migrations.CheckoutMigrations { SchemaBuilder = new SchemaBuilder(store.Configuration, transaction) };

        // The upgrade step after a fresh install finds the column and the index there already, and changes nothing.
        Assert.Equal(3, await migration.CreateAsync());
        Assert.Equal(3, await migration.UpdateFrom2Async());
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }
}
