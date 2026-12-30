using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Tests.Utilities;
using Xunit;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// RL-4 (SEC-C7): a card tester runs stolen cards through checkouts. The gate stops a network or a customer once their
/// declines reach the limit, before any provider is asked; every decline is counted once; and a store-wide run of
/// declines (testers rotating networks) triggers the store's chosen action.
/// </summary>
public sealed class PaymentVelocityGateTests
{
    private const string CardProvider = "card";
    private const string CashProvider = "cash";

    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly List<PaymentIssue> _issues = [];
    private readonly List<PaymentDeclineBlock> _blocks = [];

    [Fact]
    public async Task AfterFiveDeclinesFromOneNetwork_TheGateRefuses()
    {
        var (gate, recorder) = Create();

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var context = Context(Session("s-next", network: "203.0.113.7"), CardProvider);
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        Assert.True(context.IsRefused);
    }

    [Fact]
    public async Task AnotherNetwork_IsNotAffected()
    {
        var (gate, recorder) = Create();

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var context = Context(Session("s-other", network: "198.51.100.9"), CardProvider);
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        Assert.False(context.IsRefused);
    }

    [Fact]
    public async Task APaymentMethodThatTakesNoCardOnline_SkipsTheGate()
    {
        var (gate, recorder) = Create();

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var context = Context(Session("s-cash", network: "203.0.113.7"), CashProvider);
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        Assert.False(context.IsRefused);
    }

    [Fact]
    public async Task AMerchantInitiatedChargeOnASavedCard_SkipsTheGate()
    {
        // Arrange
        var (gate, recorder) = Create();

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7", ownerId: "customer-1"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(Session("s-renewal", network: "203.0.113.7", ownerId: "customer-1")), CardProvider)
        {
            IsOffSession = true,
        };

        // Act
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.IsRefused);
    }

    [Fact]
    public async Task TheBlock_RecordsOnePaymentIssue()
    {
        var (_, recorder) = Create();

        for (var i = 0; i < 8; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        Assert.Single(_issues, issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting);
    }

    [Fact]
    public async Task AGuestsDeclines_DoNotBlockACustomer()
    {
        var (gate, recorder) = Create();

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: $"203.0.113.{i + 10}"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var context = Context(Session("s-customer", network: "198.51.100.9", ownerId: "customer-1"), CardProvider);
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        Assert.False(context.IsRefused);
    }

    /// <summary>
    /// Review 11 (M-decline-spike-signed-in): the store's action never applied to a signed-in buyer, and an account costs a
    /// card tester nothing. It now applies to accounts that never completed a checkout; a customer who bought before pays
    /// as usual. The purchase history is read from a real YesSql store.
    /// </summary>
    [Theory]
    [InlineData(DeclineSpikeAction.Notify, false, false)]
    [InlineData(DeclineSpikeAction.RequireSignIn, true, true)]
    [InlineData(DeclineSpikeAction.PauseGuestCards, true, true)]
    public async Task AStoreWideRunOfDeclines_AppliesTheStoresAction(DeclineSpikeAction action, bool guestRefused, bool newAccountRefused)
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-velocity-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            await using var session = store.CreateSession();

            await session.SaveAsync(new CheckoutSession { SessionId = "bought-before", OwnerId = "customer-3", Status = CheckoutSessionStatus.Completed, CreatedUtc = DateTime.UtcNow, ModifiedUtc = DateTime.UtcNow }, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveAsync(new CheckoutSession { SessionId = "paid-in-cash", OwnerId = "customer-4", Status = CheckoutSessionStatus.Completed, CreatedUtc = DateTime.UtcNow, ModifiedUtc = DateTime.UtcNow }, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Round 2 (Mild): only a checkout whose card payment was captured proves the buyer; one paid in cash, or for
            // nothing, completes for free.
            var attempts = new InMemoryPaymentAttemptStore(
                new PaymentAttempt { ItemId = "card", SessionId = "bought-before", ProviderKey = CardProvider, State = PaymentAttemptState.Succeeded, ConfirmedAmount = 25m },
                new PaymentAttempt { ItemId = "cash", SessionId = "paid-in-cash", ProviderKey = CashProvider, State = PaymentAttemptState.Succeeded, ConfirmedAmount = 25m });

            await AssertTheStoresActionAsync(Create(action, session: session, attempts: attempts), guestRefused, newAccountRefused);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    /// <summary>
    /// While card payments are paused, a buyer who kept pressing Pay used up their own checkout's payments and stayed refused
    /// for a day after the pause ended. A press the pause refuses counts against nothing.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PressesRefusedWhileTheStorePausesCards_DoNotUseUpTheCheckout(bool behindAProxy)
    {
        // Arrange: the store pauses guests' cards after a run of declines.
        var (gate, recorder) = Create(DeclineSpikeAction.PauseGuestCards);

        for (var i = 0; i < 30; i++)
        {
            await recorder.RecordAsync(Session("tester-" + i, $"198.51.{i}.1"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var buyer = Session("buyer", behindAProxy ? "10.0.0.4" : "203.0.113.7", networkIsProxy: behindAProxy);

        // Act
        for (var press = 0; press < 12; press++)
        {
            var context = Context(buyer, CardProvider);
            await gate.BeginningAsync(context, TestContext.Current.CancellationToken);
            Assert.True(context.IsRefused);
        }

        // Assert
        var limiter = CreateLimiter();
        Assert.Equal(8, (await limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentBeginCheckout, "buyer", TestContext.Current.CancellationToken)).Remaining);
        Assert.Equal(120, (await limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, "store", TestContext.Current.CancellationToken)).Remaining);
    }

    /// <summary>
    /// Behind a proxy whose forwarded address no one applied, every press of Pay counted against one limit for the store, so
    /// one visitor with a few checkouts could stop everybody's payments, Pay Later included. Now a checkout counts once, only
    /// for a card, and a customer who bought before is neither counted nor stopped.
    /// </summary>
    [Fact]
    public async Task BehindAProxyNoOneApplied_CheckoutsShareABudgetThatOneCheckoutOrARegularCustomerDoesNotSpend()
    {
        // Arrange
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-velocity-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            await using var session = store.CreateSession();
            await session.SaveAsync(new CheckoutSession { SessionId = "bought-before", OwnerId = "customer-3", Status = CheckoutSessionStatus.Completed, CreatedUtc = DateTime.UtcNow, ModifiedUtc = DateTime.UtcNow }, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            var attempts = new InMemoryPaymentAttemptStore(
                new PaymentAttempt { ItemId = "card", SessionId = "bought-before", ProviderKey = CardProvider, State = PaymentAttemptState.Succeeded, ConfirmedAmount = 25m });
            var (gate, _) = Create(session: session, attempts: attempts);

            // Act: four checkouts press Pay eight times each, a regular customer and Pay Later many times, then other guests.
            for (var press = 0; press < 8; press++)
            {
                for (var checkout = 0; checkout < 4; checkout++)
                {
                    Assert.False(await BeginAsync("busy-" + checkout));
                }
            }

            for (var i = 0; i < 130; i++)
            {
                Assert.False(await BeginAsync("regular-" + i, ownerId: "customer-3"));
                Assert.False(await BeginAsync("later-" + i, provider: CashProvider));
            }

            for (var i = 0; i < 116; i++)
            {
                Assert.False(await BeginAsync("guest-" + i));
            }

            // Assert: 120 checkouts began a card payment, so other guests and new accounts wait, and nobody else.
            Assert.True(await BeginAsync("one-too-many"));
            Assert.True(await BeginAsync("one-too-many"));
            Assert.True(await BeginAsync("new-account", ownerId: "customer-2"));
            Assert.False(await BeginAsync("later", provider: CashProvider));
            Assert.False(await BeginAsync("regular", ownerId: "customer-3"));
            Assert.False(await BeginAsync("guest-0"));
            Assert.False(await BeginAsync("direct", network: "198.51.100.1", networkIsProxy: false));

            // Begins a payment as the engine does: once the gate lets it through, an attempt is recorded.
            async Task<bool> BeginAsync(string sessionId, string ownerId = null, string provider = CardProvider, string network = "10.0.0.4", bool networkIsProxy = true)
            {
                var context = Context(Session(sessionId, network, ownerId, networkIsProxy), provider);
                await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

                if (!context.IsRefused)
                {
                    await attempts.CreateAsync(new PaymentAttempt { SessionId = sessionId, ProviderKey = provider, State = PaymentAttemptState.Pending }, TestContext.Current.CancellationToken);
                }

                return context.IsRefused;
            }
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    private async Task AssertTheStoresActionAsync((PaymentVelocityGate Gate, PaymentDeclineRecorder Recorder) created, bool guestRefused, bool newAccountRefused)
    {
        var (gate, recorder) = created;

        // Thirty declines from thirty networks: no network is blocked, but the store is.
        for (var i = 0; i < 30; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: $"10.1.{i / 250}.{i % 250 + 1}"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        Assert.Single(_issues, issue => issue.Kind == PaymentIssueKinds.DeclineSpike);

        var guest = Context(Session("guest", network: "198.51.100.1"), CardProvider);
        var newAccount = Context(Session("customer", network: "198.51.100.2", ownerId: "customer-2"), CardProvider);
        var returning = Context(Session("returning", network: "198.51.100.3", ownerId: "customer-3"), CardProvider);
        var boughtForFree = Context(Session("free", network: "198.51.100.4", ownerId: "customer-4"), CardProvider);

        await gate.BeginningAsync(guest, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(newAccount, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(returning, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(boughtForFree, TestContext.Current.CancellationToken);

        Assert.Equal(guestRefused, guest.IsRefused);
        Assert.Equal(newAccountRefused, newAccount.IsRefused);
        Assert.False(returning.IsRefused);
        Assert.Equal(newAccountRefused, boughtForFree.IsRefused);
    }

    private static async Task<IStore> CreateStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));
        store.RegisterIndexes([new CheckoutSessionIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var migration = CheckoutMigrationTestHelper.Create(new SchemaBuilder(store.Configuration, transaction));
        await migration.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }

    /// <summary>
    /// L-checkout-card-testing (final review): the store-wide counter also counted declines from a network that was
    /// already blocked, so one address with client secrets it opened before its block reached the store's thirty alone,
    /// and with "require sign-in" or "pause guest cards" kept every guest from paying by card.
    /// </summary>
    [Fact]
    public async Task DeclinesFromANetworkThatIsAlreadyBlocked_DoNotCountTowardTheStoreSpike()
    {
        var (gate, recorder) = Create(DeclineSpikeAction.PauseGuestCards);

        for (var i = 0; i < 40; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        Assert.DoesNotContain(_issues, issue => issue.Kind == PaymentIssueKinds.DeclineSpike);

        var guest = Context(Session("guest", network: "198.51.100.1"), CardProvider);
        await gate.BeginningAsync(guest, TestContext.Current.CancellationToken);

        Assert.False(guest.IsRefused);
    }

    /// <summary>
    /// RL-4 (review): the recorder peeked without the lock and then recorded, so two declines at the limit in parallel
    /// both saw "allowed" before and "blocked" after, and recorded two issues.
    /// </summary>
    [Fact]
    public async Task TwoDeclinesThatReachTheLimitInParallel_RecordOneIssue()
    {
        var (_, recorder) = Create(cache: new YieldingCache(_cache));

        for (var i = 0; i < 4; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        await Task.WhenAll(
            recorder.RecordAsync(Session("s5", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken),
            recorder.RecordAsync(Session("s4", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken));

        Assert.Single(_issues, issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting);
    }

    /// <summary>
    /// RL-4 (review): a lock timeout answers "not allowed", which the recorder took for a block and reported as one.
    /// </summary>
    [Fact]
    public async Task ADeclineThatCantBeCounted_RecordsNoIssue()
    {
        var busy = new Mock<IDistributedLock>();
        busy.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((Mock.Of<ILocker>(), false));

        var (_, recorder) = Create(distributedLock: busy.Object);

        await recorder.RecordAsync(Session("s1", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);

        Assert.Empty(_issues);
    }

    /// <summary>
    /// Plan 3.3: the issue says who was blocked, with the network masked, and after how many declines.
    /// </summary>
    [Fact]
    public async Task TheIssue_NamesTheMaskedNetwork_AndTheDeclineCount()
    {
        var (_, recorder) = Create();

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var issue = Assert.Single(_issues, issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting);
        Assert.Contains("203.0.113.0/24", issue.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("203.0.113.7", issue.Error, StringComparison.Ordinal);
        Assert.EndsWith(": 5 declines within 30 minutes, blocked for 30 minutes.", issue.Error, StringComparison.Ordinal);
    }

    /// <summary>
    /// RL-2 owner decision (b): behind a proxy whose forwarded address no one applied, every buyer has the proxy's network
    /// key, and five bad cards blocked card payments for the whole store. A begin from a loopback or private connection is
    /// no longer counted or blocked per network. A public connection is counted as before, whatever headers it sends.
    /// Round 8: the header no longer decides it, so behind a load balancer that adds no X-Forwarded-For, a card tester who
    /// sends one gets nothing the other buyers don't.
    /// </summary>
    [Theory]
    [InlineData("10.0.0.2", true, false)]
    [InlineData("::ffff:192.168.1.4", true, false)]
    [InlineData("fd00::1", true, false)]
    [InlineData("203.0.113.7", true, true)]
    [InlineData("203.0.113.7", false, true)]
    [InlineData("10.0.0.2", false, false)]
    public async Task DeclinesThroughAPrivateProxyThatNoOneApplied_AreNotBlockedPerNetwork(string remoteAddress, bool forwardedHeader, bool blocked)
    {
        // Arrange: what the begin endpoint keeps on the checkout.
        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(remoteAddress);

        if (forwardedHeader)
        {
            httpContext.Request.Headers["X-Forwarded-For"] = "198.51.100.23";
        }

        var networkIsProxy = ClientNetworkKey.IsUnappliedPrivateProxy(httpContext);
        var network = ClientNetworkKey.NetworkOnly(httpContext);
        var (gate, recorder) = Create();

        for (var i = 0; i < 6; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network, networkIsProxy: networkIsProxy), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var context = Context(Session("s-next", network, networkIsProxy: networkIsProxy), CardProvider);

        // Act
        await gate.BeginningAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(blocked, context.IsRefused);
        Assert.Equal(blocked, _issues.Any(issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting));
    }

    [Fact]
    public async Task DeclinesThroughASharedProxy_StillCountForTheCustomerAndTheStore()
    {
        // Arrange
        var (gate, recorder) = Create(DeclineSpikeAction.PauseGuestCards);

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", "10.0.0.2", ownerId: "customer-1", networkIsProxy: true), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        for (var i = 0; i < 25; i++)
        {
            await recorder.RecordAsync(Session($"g{i}", "10.0.0.2", networkIsProxy: true), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var customer = Context(Session("s-customer", "10.0.0.2", ownerId: "customer-1", networkIsProxy: true), CardProvider);
        var guest = Context(Session("s-guest", "10.0.0.2", networkIsProxy: true), CardProvider);

        // Act
        await gate.BeginningAsync(customer, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(guest, TestContext.Current.CancellationToken);

        // Assert: the customer is blocked, and thirty declines raised the store-wide spike, which pauses guest cards.
        Assert.True(customer.IsRefused);
        Assert.True(guest.IsRefused);
        Assert.Contains(_issues, issue => issue.Kind == PaymentIssueKinds.DeclineSpike);
    }

    /// <summary>
    /// RL-4 (review): agent checkouts began their payments with no network key, so the gate limited them neither per
    /// network nor per agent buyer. The key an agent checkout begins with (AgentCheckoutContext.GetClientKey, the same for
    /// REST, MCP and A2A, whose request filters all set the platform) names the platform and the buyer: one buyer's
    /// declines block that buyer, and the platform's buyers together are blocked at the platform's own, higher limit.
    /// </summary>
    [Fact]
    public async Task AnAgentPlatformsBuyers_AreBlockedOneByOne_AndThePlatformAtItsOwnLimit()
    {
        // Arrange
        var (gate, recorder) = Create();

        static string Buyer(string platform, string checkout)
            => new global::CrestApps.OrchardCore.AgenticCommerce.Core.Services.AgentCheckoutContext { PlatformId = platform }.GetClientKey(checkout);

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(AgentSession($"a{i}", Buyer("platform-1", "chk-1")), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var sameBuyer = Context(AgentSession("a-next", Buyer("platform-1", "chk-1")), CardProvider);
        var otherBuyer = Context(AgentSession("b-next", Buyer("platform-1", "chk-2")), CardProvider);

        await gate.BeginningAsync(sameBuyer, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(otherBuyer, TestContext.Current.CancellationToken);

        Assert.True(sameBuyer.IsRefused);
        Assert.False(otherBuyer.IsRefused);

        // Fifty declines in all, spread over ten buyers of the platform, block the platform.
        for (var buyer = 2; buyer <= 10; buyer++)
        {
            for (var i = 0; i < 5; i++)
            {
                await recorder.RecordAsync(AgentSession($"c{buyer}-{i}", Buyer("platform-1", "chk-" + buyer)), Attempt(CardProvider), TestContext.Current.CancellationToken);
            }
        }

        var newBuyer = Context(AgentSession("d-next", Buyer("platform-1", "chk-new")), CardProvider);
        var otherPlatform = Context(AgentSession("e-next", Buyer("platform-2", "chk-1")), CardProvider);

        // Act
        await gate.BeginningAsync(newBuyer, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(otherPlatform, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(newBuyer.IsRefused);
        Assert.False(otherPlatform.IsRefused);
        Assert.Contains(_blocks, block => block.Policy == CheckoutConstants.AttemptPolicies.PaymentDeclineAgentPlatform && block.Blocked == "agent platform agent-platform:platform-1");
    }

    /// <summary>
    /// Round 6 review (S2, and its follow-up): an unregistered UCP platform's id hashes its profile's address, and an
    /// origin costs a caller nothing (a wildcard subdomain, another port), so counting by path or by origin still gave a
    /// fresh 50-decline platform budget per address. Every unregistered platform now shares one platform budget, while its
    /// buyers still count one by one.
    /// </summary>
    [Fact]
    public async Task UnregisteredPlatformsOfAnyOrigin_ShareOnePlatformDeclineBudget_AndTheirBuyersCountOneByOne()
    {
        // Arrange
        var (gate, recorder) = Create();

        // One buyer blocked on one origin doesn't stop another buyer.
        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(AgentSession($"b-{i}", UnregisteredBuyer("https://a.agent.example/p", "chk-blocked")), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var blockedBuyer = Context(AgentSession("b-next", UnregisteredBuyer("https://b.agent.example/p", "chk-blocked")), CardProvider);
        var anotherBuyer = Context(AgentSession("c-next", UnregisteredBuyer("https://a.agent.example/p", "chk-other")), CardProvider);

        await gate.BeginningAsync(blockedBuyer, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(anotherBuyer, TestContext.Current.CancellationToken);

        Assert.True(blockedBuyer.IsRefused);
        Assert.False(anotherBuyer.IsRefused);

        // Forty-five more declines, each from a new subdomain or port and a new checkout: fifty in all.
        for (var i = 0; i < 45; i++)
        {
            var profileUrl = i % 2 == 0 ? $"https://s{i}.agent.example/p" : $"https://agent.example:{8000 + i}/p";

            await recorder.RecordAsync(AgentSession($"r-{i}", UnregisteredBuyer(profileUrl, $"chk-{i}")), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var newOrigin = Context(AgentSession("new-origin", UnregisteredBuyer("https://fresh.example:9443/p", "chk-new")), CardProvider);
        var registered = Context(AgentSession("registered", new global::CrestApps.OrchardCore.AgenticCommerce.Core.Services.AgentCheckoutContext { PlatformId = "platform-1" }.GetClientKey("chk-new")), CardProvider);

        // Act
        await gate.BeginningAsync(newOrigin, TestContext.Current.CancellationToken);
        await gate.BeginningAsync(registered, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(newOrigin.IsRefused);
        Assert.False(registered.IsRefused);

        // The notice says every unregistered platform was stopped, not one platform.
        var issue = Assert.Single(_issues, issue => issue.Error?.StartsWith("every unregistered agent platform", StringComparison.Ordinal) == true);
        Assert.Contains("every unregistered agent platform", issue.Message, StringComparison.Ordinal);
        Assert.Contains("register a platform", issue.Message, StringComparison.Ordinal);
        Assert.Contains(_blocks, block => block.Policy == CheckoutConstants.AttemptPolicies.PaymentDeclineAgentPlatform && block.Blocked == "every unregistered agent platform");
    }

    private static string UnregisteredBuyer(string profileUrl, string checkout)
    {
        var context = new global::CrestApps.OrchardCore.AgenticCommerce.Core.Services.AgentCheckoutContext { PlatformId = global::CrestApps.OrchardCore.AgenticCommerce.Ucp.UcpProfileClient.GetUnregisteredPlatformId(profileUrl) };
        context.Properties[global::CrestApps.OrchardCore.AgenticCommerce.Core.Models.AgentCheckout.ProfileUrlProperty] = profileUrl;

        return context.GetClientKey(checkout);
    }

    private static CheckoutSession AgentSession(string sessionId, string clientKey)
    {
        var session = new CheckoutSession { SessionId = sessionId, Currency = "USD" };
        session.Put(new CheckoutClientInfo { NetworkKey = clientKey });

        return session;
    }

    /// <summary>
    /// Plan 3.3: the first block is handed to the block handlers (the Audit Trail integration records it), once, with the
    /// network masked.
    /// </summary>
    [Fact]
    public async Task TheFirstBlock_IsHandedToTheBlockHandlersOnce_WithTheNetworkMasked()
    {
        var (_, recorder) = Create();

        for (var i = 0; i < 8; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        var block = Assert.Single(_blocks);

        Assert.Equal(CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork, block.Policy);
        Assert.Equal("network 203.0.113.0/24", block.Blocked);
        Assert.Equal(5, block.Declines);
        Assert.Equal(TimeSpan.FromMinutes(30), block.BlockDuration);
        Assert.Equal("s4", block.CheckoutSessionId);
    }

    [Fact]
    public async Task ABlockHandlerThatThrows_DoesNotStopTheStoreCount()
    {
        var throwing = new Mock<IPaymentDeclineBlockHandler>();
        throwing.Setup(handler => handler.BlockedAsync(It.IsAny<PaymentDeclineBlock>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("The audit trail is down."));

        var (_, recorder) = Create(blockHandler: throwing.Object);

        for (var i = 0; i < 5; i++)
        {
            await recorder.RecordAsync(Session($"s{i}", network: "203.0.113.7"), Attempt(CardProvider), TestContext.Current.CancellationToken);
        }

        Assert.Single(_issues, issue => issue.Kind == PaymentIssueKinds.SuspectedCardTesting);
        Assert.Equal(25, (await CreateLimiter().PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineStore, PaymentDeclineRecorder.StoreKey, TestContext.Current.CancellationToken)).Remaining);
    }

    // Reads the cache asynchronously, so two callers interleave the way two requests on a server do.
    private sealed class YieldingCache : IDistributedCache
    {
        private readonly IDistributedCache _inner;

        public YieldingCache(IDistributedCache inner)
        {
            _inner = inner;
        }

        public byte[] Get(string key)
            => _inner.Get(key);

        public async Task<byte[]> GetAsync(string key, CancellationToken token = default)
        {
            await Task.Yield();

            return await _inner.GetAsync(key, token);
        }

        public void Refresh(string key)
            => _inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default)
            => _inner.RefreshAsync(key, token);

        public void Remove(string key)
            => _inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default)
            => _inner.RemoveAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
            => _inner.Set(key, value, options);

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
            => _inner.SetAsync(key, value, options, token);
    }
    [Fact]
    public void ADeclineIsCountedOnce_OnTheTransitionToFailed()
    {
        Assert.True(PaymentDeclineRecorder.IsNewDecline(PaymentAttemptState.Pending, PaymentAttemptState.Failed));
        Assert.False(PaymentDeclineRecorder.IsNewDecline(PaymentAttemptState.Failed, PaymentAttemptState.Failed));
        Assert.False(PaymentDeclineRecorder.IsNewDecline(PaymentAttemptState.Pending, PaymentAttemptState.Succeeded));
    }

    private DistributedAttemptLimiter CreateLimiter()
        => new(_cache, new LocalLock(NullLogger<LocalLock>.Instance), new ShellSettings { Name = "Default" }, Mock.Of<IClock>(c => c.UtcNow == DateTime.UtcNow), Options.Create(CreateOptions()), NullLogger<DistributedAttemptLimiter>.Instance);

    private static AttemptLimitOptions CreateOptions()
    {
        var options = new AttemptLimitOptions();
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginNetwork, 30, TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, 120, TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginCheckout, 8, TimeSpan.FromHours(24));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork, 5, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineSite, 15, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineCustomer, 5, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineStore, 30, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineAgentPlatform, 50, TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30));

        return options;
    }

    private (PaymentVelocityGate Gate, PaymentDeclineRecorder Recorder) Create(DeclineSpikeAction action = DeclineSpikeAction.Notify, IDistributedCache cache = null, IDistributedLock distributedLock = null, global::YesSql.ISession session = null, InMemoryPaymentAttemptStore attempts = null, IPaymentDeclineBlockHandler blockHandler = null)
    {
        var options = CreateOptions();

        var clock = new Mock<IClock>();
        clock.Setup(c => c.UtcNow).Returns(() => DateTime.UtcNow);

        var limiter = new DistributedAttemptLimiter(
            cache ?? _cache,
            distributedLock ?? new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            clock.Object,
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);

        var resolver = new Mock<ICheckoutPaymentProviderResolver>();
        resolver.Setup(r => r.GetProvider(CardProvider)).Returns(Provider(CardProvider, cardNotPresent: true));
        resolver.Setup(r => r.GetProvider(CashProvider)).Returns(Provider(CashProvider, cardNotPresent: false));

        var site = new Mock<ISite>();
        site.Setup(s => s.GetOrCreate<PaymentProtectionSettings>()).Returns(new PaymentProtectionSettings { OnDeclineSpike = action });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(s => s.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var issues = new Mock<IPaymentIssueRecorder>();
        issues.Setup(i => i.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentIssue, CancellationToken>((issue, _) => _issues.Add(issue))
            .ReturnsAsync(true);

        var localizer = new Mock<IStringLocalizer<PaymentVelocityGate>>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));

        var gate = new PaymentVelocityGate(limiter, resolver.Object, attempts ?? new InMemoryPaymentAttemptStore(), siteService.Object, session ?? Mock.Of<global::YesSql.ISession>(), localizer.Object);

        if (blockHandler is null)
        {
            var recording = new Mock<IPaymentDeclineBlockHandler>();
            recording.Setup(handler => handler.BlockedAsync(It.IsAny<PaymentDeclineBlock>(), It.IsAny<CancellationToken>()))
                .Callback<PaymentDeclineBlock, CancellationToken>((block, _) => _blocks.Add(block))
                .Returns(Task.CompletedTask);
            blockHandler = recording.Object;
        }

        var services = new ServiceCollection()
            .AddSingleton<IAttemptLimiter>(limiter)
            .AddSingleton(resolver.Object)
            .AddSingleton(issues.Object)
            .AddSingleton(blockHandler)
            .AddSingleton(Options.Create(options))
            .AddSingleton<Microsoft.Extensions.Logging.ILogger<PaymentDeclineRecorder>>(NullLogger<PaymentDeclineRecorder>.Instance)
            .BuildServiceProvider();
        var recorder = ActivatorUtilities.CreateInstance<PaymentDeclineRecorder>(services);

        return (gate, recorder);
    }

    private static ICheckoutPaymentProvider Provider(string key, bool cardNotPresent)
    {
        var provider = new Mock<ICheckoutPaymentProvider>();
        provider.SetupGet(p => p.Key).Returns(key);
        provider.SetupGet(p => p.Capabilities).Returns(new PaymentProviderCapabilities { SupportsOneTimePayments = true, IsCardNotPresent = cardNotPresent, DefersPayment = !cardNotPresent });

        return provider.Object;
    }

    private static CheckoutSession Session(string sessionId, string network, string ownerId = null, bool networkIsProxy = false)
    {
        var session = new CheckoutSession { SessionId = sessionId, OwnerId = ownerId, Currency = "USD" };
        session.Put(new CheckoutClientInfo { NetworkKey = ClientNetworkKey.FromAddress(network), NetworkIsProxy = networkIsProxy });

        return session;
    }

    private static PaymentAttempt Attempt(string providerKey)
        => new() { ItemId = Guid.NewGuid().ToString("N"), ProviderKey = providerKey, State = PaymentAttemptState.Failed };

    private static CheckoutPaymentBeginningContext Context(CheckoutSession session, string providerKey)
        => new(new CheckoutFlow(session), providerKey);
}
