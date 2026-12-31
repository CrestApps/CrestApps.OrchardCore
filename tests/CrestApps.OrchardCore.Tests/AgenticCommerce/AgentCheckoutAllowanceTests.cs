using System.Reflection;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.AgenticCommerce.Core.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Endpoints;
using CrestApps.OrchardCore.AgenticCommerce.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Migrations;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// SEC-C14 (round 5 review): the platform's lock is held only to count, make and commit a new checkout, never across its
/// pricing; a lock that can't be taken answers "busy, try again", not the cap's "too many"; and a caller in the middle of
/// a unit of work of its own (the store assistant's tool) never has it committed under it.
/// </summary>
public sealed class AgentCheckoutAllowanceTests : IAsyncLifetime
{
    private const string PlatformId = "platform-1";

    private static readonly DateTime _now = new(2026, 11, 11, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-agent-allowance-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new AgentPlatformIndexProvider(), new AgentCheckoutIndexProvider()], AgenticCommerceStorage.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(AgenticCommerceStorage.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        await new AgenticCommerceMigrations(steps: null) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ACheckoutIsPriced_WithoutHoldingThePlatformsLock()
    {
        // Arrange: pricing resolves the items, and asks then whether the platform's lock is free.
        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        bool? lockFreeWhilePricing = null;

        async Task<AgentItem> ResolveWhilePricingAsync()
        {
            var (locker, locked) = await locks.TryAcquireLockAsync(AgentCheckoutAllowance.GetLockKey(PlatformId), TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(10));

            if (locked)
            {
                await locker.DisposeAsync();
            }

            lockFreeWhilePricing = locked;

            throw new OperationCanceledException("Stops the checkout once the pricing has been seen.");
        }

        var items = new Mock<IAgentItemResolver>();
        items.Setup(resolver => resolver.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(ResolveWhilePricingAsync);

        var services = CreateServices(Mock.Of<IAgentCheckoutStore>(), Mock.Of<ISession>(), locks, items.Object);

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => services.GetRequiredService<AgentCheckoutService>().CreateAsync(
            new AgentCheckoutContext { PlatformId = PlatformId, Protocol = "ucp", OwnsUnitOfWork = true },
            new AgentCheckoutInput { Lines = [new AgentCheckoutLineInput { ItemId = "mug", Quantity = 1 }] },
            TestContext.Current.CancellationToken));

        // Assert
        Assert.True(lockFreeWhilePricing);
    }

    [Fact]
    public async Task WhenThePlatformsLockIsBusy_TheNewCheckoutIsRefusedAsBusy_NotAsTooMany()
    {
        // Arrange
        var store = new Mock<IAgentCheckoutStore>();
        var services = CreateServices(store.Object, Mock.Of<ISession>(), NeverLocks(), Mock.Of<IAgentItemResolver>());
        var checkout = new AgentCheckout { ItemId = "checkout-1", PlatformId = PlatformId, Lines = [] };

        // Act
        var result = await services.GetRequiredService<AgentCheckoutService>().OpenWithinAllowanceAsync(
            checkout,
            new AgentCheckoutView(),
            new AgentCheckoutContext { PlatformId = PlatformId, OwnsUnitOfWork = true },
            new AgenticCommerceSettings(),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AgentCheckoutFailure.Busy, result.Failure);
        store.Verify(value => value.CreateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task WhenThePlatformsLockIsBusy_ACartIsRefusedWith409AndRetryAfter()
    {
        // Arrange
        var store = new Mock<IAgentCheckoutStore>();
        var services = CreateServices(store.Object, Mock.Of<ISession>(), NeverLocks(), Mock.Of<IAgentItemResolver>());
        var httpContext = new DefaultHttpContext { RequestServices = services };

        new AgentRequest
        {
            Platform = new AgentPlatform { ItemId = PlatformId },
            Version = "2026-08-25",
            Json = JsonNode.Parse("""{ "line_items": [ { "item": { "id": "mug" }, "quantity": 1 } ] }"""),
            Context = new AgentCheckoutContext { PlatformId = PlatformId, OwnsUnitOfWork = true },
        }.Set(httpContext);

        var method = typeof(UcpCatalogEndpoints).GetMethod("CreateCartAsync", BindingFlags.NonPublic | BindingFlags.Static);
        var arguments = method.GetParameters()
            .Select(parameter => parameter.ParameterType == typeof(HttpContext) ? httpContext : services.GetRequiredService(parameter.ParameterType))
            .ToArray();

        // Act
        var task = (Task)method.Invoke(null, arguments);
        await task;
        var result = task.GetType().GetProperty("Result").GetValue(task);

        // Assert
        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.Equal("1", httpContext.Response.Headers.RetryAfter.ToString());
        store.Verify(value => value.CreateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>
    /// The store assistant's tool starts a checkout in the middle of a chat turn, whose documents were loaded before and
    /// are saved after. Committing the request's unit of work in between detached them, so their save no longer updated
    /// them. A checkout for a caller that doesn't own its unit of work joins it instead, all the way through: its items
    /// are priced, its order is made (holding stock) and its store checkout is started, and none of it is committed under
    /// the caller.
    /// </summary>
    [Fact]
    public async Task ACheckoutStartedByTheStoreAssistant_LeavesTheChatsUnitOfWorkUncommitted()
    {
        // Arrange: a document the chat turn loaded before calling the tool.
        await using (var seed = _store.CreateSession())
        {
            await new AgentPlatformStore(seed).CreateAsync(new AgentPlatform { ItemId = "loaded-1", Name = "Before" }, TestContext.Current.CancellationToken);
            await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var platforms = new AgentPlatformStore(session);
            var loaded = await platforms.FindByIdAsync("loaded-1", TestContext.Current.CancellationToken);
            var services = CreateServices(new AgentCheckoutStore(session), session, new LocalLock(NullLogger<LocalLock>.Instance), SellsMugs(), StartsStoreCheckouts);

            // Act: the tool's call, then the chat turn saves what it loaded.
            var result = await services.GetRequiredService<AgentCheckoutService>().CreateAsync(
                new AgentCheckoutContext { PlatformId = AgentCommerceToolBase.AssistantPlatformId, Protocol = AgenticCommerceConstants.Protocols.Assistant },
                new AgentCheckoutInput { Lines = [new AgentCheckoutLineInput { ItemId = "mug", Quantity = 1 }] },
                TestContext.Current.CancellationToken);

            loaded.Name = "After";
            await platforms.UpdateAsync(loaded, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, result.Error);
            Assert.Equal(("order-1", "store-checkout-1"), (result.Checkout.OrderId, result.Checkout.CheckoutSessionId));
        }

        // Assert: one copy of the document, with the change, and the checkout saved with it.
        await using var reader = _store.CreateSession();
        var copies = await reader.Query<AgentPlatform, AgentPlatformIndex>(index => index.ItemId == "loaded-1", collection: AgenticCommerceStorage.CollectionName).ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal("After", Assert.Single(copies).Name);
        Assert.Equal(1, await new AgentCheckoutStore(reader).CountOpenAsync(AgentCommerceToolBase.AssistantPlatformId, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Round 6: the embedded checkout's state request built its context without owning its unit of work, so a store
    /// checkout it started no longer committed its stock hold at once, and a buyer who had just taken the last units
    /// elsewhere got a failed save at the end of the request instead of the out-of-stock answer. The request does nothing
    /// else with its unit of work, so it owns it.
    /// </summary>
    [Fact]
    public async Task TheEmbeddedCheckoutsStateRequest_OwnsItsUnitOfWork()
    {
        // Arrange
        var site = new SiteSettings();
        var siteService = new Mock<ISiteService>();

        site.Put(new AgenticCommerceSettings { AllowEmbeddedCheckout = true });
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var platforms = new Mock<IAgentPlatformStore>();
        platforms.Setup(store => store.FindByIdAsync(PlatformId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPlatform { ItemId = PlatformId, Protocols = [AgenticCommerceConstants.Protocols.Ucp], EmbeddedCheckoutOrigins = ["https://agent.example"] });

        AgentCheckoutContext seen = null;
        var checkouts = new Mock<IAgentCheckoutService>();
        checkouts.Setup(service => service.GetAsync(It.IsAny<AgentCheckoutContext>(), "checkout-1", It.IsAny<CancellationToken>()))
            .Callback((AgentCheckoutContext context, string _, CancellationToken _) => seen = context)
            .ReturnsAsync(new AgentCheckoutResult());

        var clock = Mock.Of<IClock>(value => value.UtcNow == _now);
        var urls = new AgentSiteUrls(new HttpContextAccessor(), siteService.Object, new SignedTokenService(new EphemeralDataProtectionProvider(), clock));
        var embedded = new EmbeddedCheckoutService(
            new EmbeddedCheckoutPolicy(siteService.Object, platforms.Object, linkGenerator: null, clock),
            siteService.Object,
            platforms.Object,
            Mock.Of<IAgentCheckoutStore>(),
            checkouts.Object,
            mapper: null,
            new UcpProfileBuilder([], checkouts.Object, Mock.Of<IMerchantSigningKeyService>(), urls),
            urls,
            signedTokens: null,
            cookie: null,
            linkGenerator: null,
            clock,
            NullLogger<EmbeddedCheckoutService>.Instance);

        // Act
        await embedded.GetCheckoutJsonAsync(new AgentCheckout { ItemId = "checkout-1", PlatformId = PlatformId, ProtocolVersion = UcpConstants.Versions[0] }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(seen?.OwnsUnitOfWork);

        // It only reads for the page: a store checkout it starts belongs to the buyer of the one before (#1787).
        Assert.False(seen.IsBuyersBrowser);
    }

    [Fact]
    public async Task TheStoreAssistantsCheckouts_AreCountedForEachShopper()
    {
        // Arrange: each shopper may have a tenth of the allowance, and eleven of them use theirs.
        var settings = new AgenticCommerceSettings { MaxOpenCheckoutsPerPlatform = 120 };

        for (var shopper = 1; shopper <= 11; shopper++)
        {
            await OpenByAssistantAsync("198.51.100." + shopper, count: 12, settings);
        }

        // Act and Assert
        Assert.True(await IsFullForAssistantAsync("198.51.100.1", settings));
        Assert.False(await IsFullForAssistantAsync("198.51.100.99", settings));
        Assert.False(await IsFullForAssistantAsync("user-1", settings));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 5)]
    [InlineData(30, 10)]
    [InlineData(120, 12)]
    public async Task TheStoreAssistant_LeavesEachShopperTenCheckouts_WhenTheAllowanceIsLow(int allowance, int expected)
    {
        // Arrange
        var settings = new AgenticCommerceSettings { MaxOpenCheckoutsPerPlatform = allowance };

        await OpenByAssistantAsync("198.51.100.1", count: expected - 1, settings);

        // Act and Assert
        Assert.False(await IsFullForAssistantAsync("198.51.100.1", settings));

        await OpenByAssistantAsync("198.51.100.1", count: 1, settings);

        Assert.True(await IsFullForAssistantAsync("198.51.100.1", settings));
    }

    [Fact]
    public async Task TheStoreAssistantsCheckouts_OfShoppersWhoCannotBeToldApart_ShareTheAllowance()
    {
        // Arrange: known shoppers don't count toward it.
        var settings = new AgenticCommerceSettings { MaxOpenCheckoutsPerPlatform = 20 };

        await OpenByAssistantAsync("198.51.100.1", count: 2, settings);
        await OpenByAssistantAsync(shopper: null, count: 19, settings);

        // Act and Assert
        Assert.False(await IsFullForAssistantAsync(shopper: null, settings));

        await OpenByAssistantAsync(shopper: null, count: 1, settings);

        Assert.True(await IsFullForAssistantAsync(shopper: null, settings));
        Assert.False(await IsFullForAssistantAsync("198.51.100.2", settings));
    }

    /// <summary>
    /// What owning the unit of work buys: when another buyer took the last units first, the store checkout's start is
    /// refused at once with the out-of-stock answer. A caller that doesn't own its unit of work gets no such answer: its
    /// hold is checked when its unit of work is saved, which fails then (on the embedded checkout's state request before
    /// round 6, a server error).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenAnotherBuyerTookTheLastUnits_AnOwnerOfItsUnitOfWorkIsToldAtOnce(bool ownsUnitOfWork)
    {
        // Arrange: the commit of the new order's stock hold loses to another buyer's. An owner of its unit of work commits
        // once before that, to read the checkout as it is now.
        var session = new Mock<ISession>();
        var commits = session.SetupSequence(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()));

        if (ownsUnitOfWork)
        {
            commits.Returns(Task.CompletedTask);
        }

        commits
            .ThrowsAsync(new ConcurrencyException(new Document()))
            .Returns(Task.CompletedTask)
            .Returns(Task.CompletedTask);

        var store = new Mock<IAgentCheckoutStore>();
        store.Setup(value => value.FindByIdAsync("checkout-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentCheckout
            {
                ItemId = "checkout-1",
                PlatformId = PlatformId,
                Status = AgentCheckoutStatus.Incomplete,
                Lines = [new AgentCheckoutLineInput { ItemId = "mug", Quantity = 1 }],
                ExpiresUtc = _now.AddHours(1),
            });

        var services = CreateServices(store.Object, session.Object, new LocalLock(NullLogger<LocalLock>.Instance), SellsMugs(), StartsStoreCheckouts);

        // Act
        var get = services.GetRequiredService<AgentCheckoutService>().GetAsync(
            new AgentCheckoutContext { PlatformId = PlatformId, Protocol = AgenticCommerceConstants.Protocols.Ucp, OwnsUnitOfWork = ownsUnitOfWork },
            "checkout-1",
            TestContext.Current.CancellationToken);

        // Assert
        if (ownsUnitOfWork)
        {
            var result = await get;

            Assert.Contains(result.View.Messages, message => message.Code == AgentMessageCodes.OutOfStock && message.Content.Contains("Someone else is buying"));
            Assert.Null(result.Checkout.OrderId);
        }
        else
        {
            await Assert.ThrowsAsync<ConcurrencyException>(() => get);
        }
    }

    [Fact]
    public async Task ANewCheckout_MakesNoOrder_WhenTheAgentStoppedWaitingWhileItWasPriced()
    {
        // Arrange
        using var agent = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var items = new Mock<IAgentItemResolver>();
        items.Setup(resolver => resolver.ResolveAsync("mug", It.IsAny<CancellationToken>()))
            .Callback(agent.Cancel)
            .ReturnsAsync(new AgentItem("mug", "mug-item", null));

        var services = CreateServices(Mock.Of<IAgentCheckoutStore>(), Mock.Of<ISession>(), new LocalLock(NullLogger<LocalLock>.Instance), items.Object, StartsStoreCheckouts);

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => services.GetRequiredService<AgentCheckoutService>().CreateAsync(
            new AgentCheckoutContext { PlatformId = PlatformId, Protocol = AgenticCommerceConstants.Protocols.Ucp, OwnsUnitOfWork = true },
            new AgentCheckoutInput { Lines = [new AgentCheckoutLineInput { ItemId = "mug", Quantity = 1 }] },
            agent.Token));

        // Assert
        Mock.Get(services.GetRequiredService<global::CrestApps.OrchardCore.Orders.Core.Services.IOrderService>()).VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACheckoutThatEnds_DoesNotKeepWhoItWasCountedFor(bool isCanceled)
    {
        // Arrange
        var checkout = new AgentCheckout
        {
            ItemId = "checkout-1",
            PlatformId = AgentCommerceToolBase.AssistantPlatformId,
            Status = AgentCheckoutStatus.Incomplete,
            Lines = [],
            Signals = new() { ["ip"] = "203.0.113.7" },
            ExpiresUtc = _now.AddHours(isCanceled ? 1 : -1),
        };
        checkout.SetProperty(AgentCheckout.ShopperProperty, AgentCheckoutAllowance.GetShopperKey(CreateAssistantContext("203.0.113.7")));

        var store = new Mock<IAgentCheckoutStore>();
        store.Setup(value => value.FindByIdAsync("checkout-1", It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var service = CreateServices(store.Object, Mock.Of<ISession>(), new LocalLock(NullLogger<LocalLock>.Instance), Mock.Of<IAgentItemResolver>()).GetRequiredService<AgentCheckoutService>();
        var context = CreateAssistantContext("203.0.113.7");

        // Act
        var result = isCanceled
            ? await service.CancelAsync(context, "checkout-1", intentTrace: null, TestContext.Current.CancellationToken)
            : await service.GetAsync(context, "checkout-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Checkout.IsTerminal);
        Assert.Empty(result.Checkout.Signals);
        Assert.Null(result.Checkout.GetProperty(AgentCheckout.ShopperProperty));
    }

    private async Task OpenByAssistantAsync(string shopper, int count, AgenticCommerceSettings settings)
    {
        await using var session = _store.CreateSession();
        var service = CreateServices(new AgentCheckoutStore(session), session, new LocalLock(NullLogger<LocalLock>.Instance), Mock.Of<IAgentItemResolver>()).GetRequiredService<AgentCheckoutService>();

        for (var i = 0; i < count; i++)
        {
            var context = CreateAssistantContext(shopper);

            Assert.True((await service.OpenWithinAllowanceAsync(
                new AgentCheckout { ItemId = $"{shopper ?? "nobody"}-{Guid.NewGuid():N}"[..26], PlatformId = context.PlatformId, Protocol = context.Protocol, Lines = [], ExpiresUtc = _now.AddHours(1) },
                new AgentCheckoutView(),
                context,
                settings,
                TestContext.Current.CancellationToken)).Succeeded);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<bool> IsFullForAssistantAsync(string shopper, AgenticCommerceSettings settings)
    {
        await using var session = _store.CreateSession();

        return await new AgentCheckoutStore(session).IsFullAsync(CreateAssistantContext(shopper), settings, TestContext.Current.CancellationToken);
    }

    private static AgentCheckoutContext CreateAssistantContext(string shopper)
        => new()
        {
            PlatformId = AgentCommerceToolBase.AssistantPlatformId,
            Protocol = AgenticCommerceConstants.Protocols.Assistant,
            ClientAddress = shopper,
        };

    private static IAgentItemResolver SellsMugs()
    {
        var items = new Mock<IAgentItemResolver>();
        items.Setup(resolver => resolver.ResolveAsync("mug", It.IsAny<CancellationToken>())).ReturnsAsync(new AgentItem("mug", "mug-item", null));

        return items.Object;
    }

    // Prices the agent's items, makes their order and starts its store checkout, as the store's own services do.
    private static void StartsStoreCheckouts(IServiceCollection services)
    {
        var carts = new Mock<global::CrestApps.OrchardCore.Carts.Core.Services.ICartService>();
        carts.Setup(service => service.PriceAsync(It.IsAny<global::CrestApps.OrchardCore.Carts.Core.Models.Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((global::CrestApps.OrchardCore.Carts.Core.Models.Cart cart, CancellationToken _) => new global::CrestApps.OrchardCore.Carts.Core.Models.CartPricing
            {
                Cart = cart,
                Currency = "USD",
                Lines = [.. cart.Lines.Select(line => new global::CrestApps.OrchardCore.Carts.Core.Models.CartLinePricing { Line = line, Title = "Mug", UnitPrice = 10m, LineTotal = 10m * line.Quantity, MaxQuantity = 5 })],
            });

        var orders = new Mock<global::CrestApps.OrchardCore.Orders.Core.Services.IOrderService>();
        orders.Setup(service => service.CreateFromCartAsync(It.IsAny<global::CrestApps.OrchardCore.Carts.Core.Models.CartPricing>(), It.IsAny<Action<global::CrestApps.OrchardCore.Orders.Core.Models.Order>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new global::CrestApps.OrchardCore.Orders.Core.Services.OrderCreationResult(new global::CrestApps.OrchardCore.Orders.Core.Models.Order { ItemId = "order-1" }, []));

        var engine = new Mock<global::CrestApps.OrchardCore.Checkout.Services.ICheckoutEngine>();
        engine.Setup(service => service.StartAsync(It.IsAny<global::CrestApps.OrchardCore.Checkout.Services.StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new global::CrestApps.OrchardCore.Checkout.CheckoutSession { SessionId = "store-checkout-1", Status = global::CrestApps.OrchardCore.Checkout.CheckoutSessionStatus.Pending, Currency = "USD" });

        services.AddSingleton(carts.Object).AddSingleton(orders.Object).AddSingleton(engine.Object);
    }

    private static IDistributedLock NeverLocks()
    {
        var locks = new Mock<IDistributedLock>();
        locks.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync((null, false));

        return locks.Object;
    }

    private static ServiceProvider CreateServices(IAgentCheckoutStore store, ISession session, IDistributedLock locks, IAgentItemResolver items, Action<IServiceCollection> configure = null)
    {
        var site = new SiteSettings();
        var siteService = new Mock<ISiteService>();

        site.Put(new AgenticCommerceSettings());
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var clock = Mock.Of<IClock>(value => value.UtcNow == _now);
        var services = new ServiceCollection()
            .AddSingleton(store)
            .AddSingleton(session)
            .AddSingleton(locks)
            .AddSingleton(items)
            .AddSingleton(siteService.Object)
            .AddSingleton(clock)
            .AddSingleton(new AgentSiteUrls(new HttpContextAccessor(), siteService.Object, new SignedTokenService(new EphemeralDataProtectionProvider(), clock)))
            .AddSingleton(Mock.Of<IAgentCheckoutService>())
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<AgentCheckoutSteps>()
            .AddSingleton<AgentCheckoutService>();

        configure?.Invoke(services);

        // Every other dependency of the agent checkout is a loose mock: nothing in these calls needs it to answer.
        foreach (var parameter in typeof(AgentCheckoutService).GetConstructors()[0].GetParameters())
        {
            if (parameter.ParameterType.IsInterface &&
                !parameter.ParameterType.IsGenericType &&
                !services.Any(descriptor => descriptor.ServiceType == parameter.ParameterType))
            {
                services.AddSingleton(parameter.ParameterType, ((Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(parameter.ParameterType))).Object);
            }
        }

        return services.BuildServiceProvider();
    }
}
