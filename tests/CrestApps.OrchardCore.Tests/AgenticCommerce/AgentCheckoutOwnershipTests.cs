using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// Who a new agent checkout belongs to (#1787). The store gives a guest's checkout to the request that starts it. For the
/// store's assistant that request is often not the shopper's browser but whoever carries their words, such as a text
/// provider, and the hand-off link was then refused to the shopper: only a request of the buyer's own browser keeps the
/// checkout, any other leaves it for the link.
/// </summary>
public sealed class AgentCheckoutOwnershipTests
{
    private const string TokenOfTheRequest = "hash-of-the-token-the-request-was-given";

    private static readonly DateTime _now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task CreateAsync_ForAnAnonymousShopperWhoseBrowserIsNotTheRequest_LeavesTheCheckoutForTheHandoffLink()
    {
        // Arrange: the assistant runs in an anonymous request, so the store checkout gets that request's guest token.
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, GuestTokenHash = TokenOfTheRequest };
        var service = CreateService(session);

        // Act
        var result = await service.CreateAsync(AssistantContext(), Input(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Null(session.OwnerId);
        Assert.Null(session.GuestTokenHash);
    }

    [Fact]
    public async Task CreateAsync_FromTheBuyersOwnBrowser_KeepsTheCheckoutInThatBrowser()
    {
        // Arrange: an in-page assistant, or the embedded checkout, asks from the browser that got the token.
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, GuestTokenHash = TokenOfTheRequest };
        var context = AssistantContext();

        context.IsBuyersBrowser = true;

        // Act
        await CreateService(session).CreateAsync(context, Input(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(session.OwnerId);
        Assert.Equal(TokenOfTheRequest, session.GuestTokenHash);
    }

    [Fact]
    public async Task CreateAsync_FromTheBrowserOfABuyerWhoIsSignedIn_BelongsToThem()
    {
        // Arrange: the store checkout takes the request's user as its owner.
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, OwnerId = "buyer-1" };
        var context = AssistantContext();

        context.IsBuyersBrowser = true;
        context.UserId = "buyer-1";

        // Act
        await CreateService(session).CreateAsync(context, Input(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("buyer-1", session.OwnerId);
    }

    /// <summary>
    /// A client's key never owns a checkout, so nobody has to sign in as it to pay.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateAsync_InARequestSignedInWithAKey_NeverBelongsToTheKey(bool isBuyersBrowser)
    {
        // Arrange
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, OwnerId = "apikey:1" };
        var context = AssistantContext();

        context.IsBuyersBrowser = isBuyersBrowser;

        // Act
        await CreateService(session).CreateAsync(context, Input(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(session.OwnerId);
        Assert.Null(session.GuestTokenHash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("buyer-1")]
    public async Task CreateAsync_ForAPlatform_BelongsToTheLinkedBuyerOrNobody(string linkedBuyer)
    {
        // Arrange: a platform's request is signed in as the platform, which the store checkout takes as its owner.
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, OwnerId = "agent-platform:platform-1" };
        var context = new AgentCheckoutContext { PlatformId = "platform-1", Protocol = AgenticCommerceConstants.Protocols.Acp, UserId = linkedBuyer };

        // Act
        await CreateService(session).CreateAsync(context, Input(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(linkedBuyer, session.OwnerId);
        Assert.Null(session.GuestTokenHash);
    }

    /// <summary>
    /// A store checkout that replaces a signed-in buyer's is started for them, so it has the steps their account needs before
    /// the agent can pay.
    /// </summary>
    [Fact]
    public async Task GetAsync_WhenASignedInBuyersCheckoutEnded_StartsTheNextOneForThem()
    {
        // Arrange
        var ended = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Canceled, OwnerId = "buyer-1" };
        var next = new CheckoutSession { SessionId = "session-2", Status = CheckoutSessionStatus.Pending };
        var checkout = new AgentCheckout
        {
            ItemId = "agent-checkout-1",
            PlatformId = "platform-1",
            CheckoutSessionId = "session-1",
            Lines = [new AgentCheckoutLineInput { ItemId = "item-1", Quantity = 1 }],
            ExpiresUtc = _now.AddHours(1),
        };
        var started = new List<StartCheckoutRequest>();

        // Act
        var result = await CreateService(next, checkout, ended, started).GetAsync(
            new AgentCheckoutContext { PlatformId = "platform-1", Protocol = AgenticCommerceConstants.Protocols.Acp },
            checkout.ItemId,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("buyer-1", Assert.Single(started).OwnerId);
        Assert.Equal("buyer-1", next.OwnerId);
    }

    private static AgentCheckoutContext AssistantContext()
        => new() { PlatformId = "site-assistant", Protocol = AgenticCommerceConstants.Protocols.Assistant };

    private static AgentCheckoutInput Input()
        => new() { Lines = [new AgentCheckoutLineInput { ItemId = "item-1", Quantity = 1 }] };

    // The service over an engine that starts the given store checkout.
    private static AgentCheckoutService CreateService(CheckoutSession session, AgentCheckout stored = null, CheckoutSession previous = null, List<StartCheckoutRequest> started = null)
    {
        var checkouts = new Mock<IAgentCheckoutStore>();
        var sessions = new Mock<ICheckoutSessionStore>();

        if (stored is not null)
        {
            checkouts.Setup(store => store.FindByIdAsync(stored.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(stored);
            sessions.Setup(store => store.GetAsync(previous.SessionId, It.IsAny<CancellationToken>())).ReturnsAsync(previous);
        }

        var engine = new Mock<ICheckoutEngine>();
        var carts = new Mock<ICartService>();
        var orders = new Mock<IOrderService>();
        var items = new Mock<IAgentItemResolver>();
        var siteService = new Mock<ISiteService>();

        engine.Setup(checkout => checkout.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .Callback((StartCheckoutRequest request, CancellationToken _) => started?.Add(request))
            .ReturnsAsync(session);
        carts.Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing
            {
                Cart = cart,
                Currency = "USD",
                Lines = [.. cart.Lines.Select(line => new CartLinePricing { Line = line, Title = "Shirt", UnitPrice = 10m, LineTotal = 10m })],
            });
        orders.Setup(service => service.CreateFromCartAsync(It.IsAny<CartPricing>(), It.IsAny<Action<Order>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderCreationResult(new Order { ItemId = "order-1", Currency = "USD" }, []));
        items.Setup(resolver => resolver.ResolveAsync("item-1", It.IsAny<CancellationToken>())).ReturnsAsync(new AgentItem("item-1", "product-1", "variant-1"));
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings());

        return new AgentCheckoutService(
            checkouts.Object,
            sessions.Object,
            engine.Object,
            carts.Object,
            orders.Object,
            Mock.Of<IOrderStore>(),
            [],
            [],
            new AgentCheckoutSteps([], [], new PassThroughLocalizer()),
            [],
            [],
            Mock.Of<ICheckoutPaymentProviderResolver>(),
            items.Object,
            siteService.Object,
            new AgentSiteUrls(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }, siteService.Object, new SignedTokenService(new EphemeralDataProtectionProvider(), new TestClock(_now))),
            new LocalLock(NullLogger<LocalLock>.Instance),
            Mock.Of<global::YesSql.ISession>(),
            new TestClock(_now),
            NullLogger<AgentCheckoutService>.Instance,
            new PassThroughLocalizer());
    }

    private sealed class PassThroughLocalizer : IStringLocalizer<AgentCheckoutService>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
