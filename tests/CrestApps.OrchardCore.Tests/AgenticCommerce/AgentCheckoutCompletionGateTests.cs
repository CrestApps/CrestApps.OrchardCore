using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Ap2;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Security;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// SEC-C8, through <see cref="AgentCheckoutService"/>: the AP2 mandate gate runs on every completion that pays, the one
/// that finishes a delegated 3-D Secure payment included, so a checkout is never paid without a mandate for it as it
/// stands, buyer included, and the verified mandate is there for the receipt.
/// </summary>
public sealed class AgentCheckoutCompletionGateTests
{
    private const string Version = "2026-08-25";
    private const string CheckoutId = "chk_test";

    private static readonly DateTime _now = DateTimeOffset.FromUnixTimeSeconds(Ap2TestMandates.Now).UtcDateTime;

    private readonly EcJsonWebKey _userKey = Ap2TestMandates.NewKey("user-1");
    private readonly EcJsonWebKey _agentKey = Ap2TestMandates.NewKey("agent-1");
    private readonly EcJsonWebKey _merchantKey = Ap2TestMandates.NewKey("merchant-1");
    private readonly Mock<ICheckoutEngine> _engine = new();
    private readonly CheckoutSession _storeCheckout = new() { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, Currency = "USD" };
    private readonly Mock<ICheckoutSessionStore> _storeCheckouts = new();
    private readonly Mock<IAgentCheckoutStore> _checkouts = new();
    private readonly AgentCheckout _checkout;
    private readonly Ap2CompletionGate _gate;
    private readonly AgentCheckoutService _service;

    private int _payments;

    public AgentCheckoutCompletionGateTests()
    {
        _checkout = new AgentCheckout
        {
            ItemId = CheckoutId,
            PlatformId = "platform-1",
            Protocol = AgenticCommerceConstants.Protocols.Ucp,
            Currency = "USD",
            Status = AgentCheckoutStatus.ReadyForComplete,
            Lines = [new AgentCheckoutLineInput { ItemId = "SKU-A", Quantity = 2 }],
            Buyer = new AgentBuyer { Email = "buyer@example.com" },
            CheckoutSessionId = "session-1",
            OrderId = "order-1",
            ExpiresUtc = _now.AddHours(1),
        };
        _checkout.AppliedLines = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(_checkout.Lines, JsonSerializerOptions.Web))));
        _checkout.SetProperty(Ap2CompletionGate.RequiredProperty, "true");
        _checkout.SetProperty(DelegatedAuthentication.AgentRunsThreeDSecureProperty, "true");

        var keys = new Mock<IMerchantSigningKeyService>();

        keys.Setup(service => service.GetPublishedKeysAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Ap2TestMandates.PublicOf(_merchantKey)]);
        _gate = new Ap2CompletionGate(keys.Object, new TestClock(_now));

        // The bank asks for 3-D Secure the first time; the payment with the agent's result goes through.
        _engine.Setup(engine => engine.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ++_payments == 1
                ? new PaymentBeginOutcome { Declined = true, RequiresAuthentication = true }
                : new PaymentBeginOutcome { Succeeded = true });
        _engine.Setup(engine => engine.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Completed });

        _service = CreateService();
    }

    /// <summary>
    /// Review 11 (M-agent-installment-network): an agent payment began with no client network, so the card-testing limits
    /// on a network never applied to it. Its buyers have no address of their own, so the platform is the network.
    /// </summary>
    [Fact]
    public async Task CompleteAsync_BeginsThePaymentWithThePlatformAsItsNetwork()
    {
        // Arrange
        BeginPaymentOptions begun = null;

        _engine.Setup(engine => engine.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .Callback((string _, BeginPaymentOptions options, CancellationToken _) => begun = options)
            .ReturnsAsync(new PaymentBeginOutcome { Declined = true });

        // Act
        await _service.CompleteAsync(Context(), CheckoutId, Payment(CreateMandate()), update: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(begun);
        // Round 2, #3: counted for this buyer of the platform, which the platform's own key is read from.
        Assert.Equal(CrestApps.OrchardCore.Core.Throttling.ClientNetworkKey.ForAgentPlatform("platform-1"), CrestApps.OrchardCore.Core.Throttling.ClientNetworkKey.GetAgentPlatform(begun.ClientNetworkKey));
    }

    /// <summary>
    /// The buyer pays from the hand-off page while the agent changes the items, or while the time of the checkout runs out. The
    /// paid checkout and its order are kept: a new one would have the buyer pay again.
    /// </summary>
    [Theory]
    [InlineData(CheckoutCompletionStatus.AlreadyCompleted, CheckoutSessionStatus.Completed, AgentCheckoutFailure.InvalidState)]
    [InlineData(CheckoutCompletionStatus.Pending, CheckoutSessionStatus.Pending, AgentCheckoutFailure.Busy)]
    public async Task UpdateAsync_WhenTheBuyerPaysMeanwhile_KeepsTheStoreCheckout(CheckoutCompletionStatus answer, CheckoutSessionStatus stored, AgentCheckoutFailure expected)
    {
        // Arrange
        _engine.Setup(engine => engine.CancelUnlessPaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => _storeCheckout.Status = stored)
            .ReturnsAsync(new CheckoutCompletionResult { Status = answer });

        // Act
        var result = await _service.UpdateAsync(Context(), CheckoutId, new AgentCheckoutUpdate { Lines = [new AgentCheckoutLineInput { ItemId = "SKU-A", Quantity = 3 }] }, TestContext.Current.CancellationToken);

        // Assert: the agent is told, and nothing of the change is made or saved.
        Assert.Equal(expected, result.Failure);
        Assert.Equal(("session-1", "order-1", 2), (_checkout.CheckoutSessionId, _checkout.OrderId, Assert.Single(_checkout.Lines).Quantity));
        _checkouts.Verify(store => store.UpdateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Never);
        _engine.Verify(engine => engine.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompleteAsync_WithOtherItems_WhenTheBuyerPaysMeanwhile_PaysNothingMore()
    {
        // Arrange: a checkout that takes changes as it is completed.
        _checkout.SetProperty(Ap2CompletionGate.RequiredProperty, "false");
        _engine.Setup(engine => engine.CancelUnlessPaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => _storeCheckout.Status = CheckoutSessionStatus.Completed)
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.AlreadyCompleted });

        // Act
        var result = await _service.CompleteAsync(Context(), CheckoutId, Payment(CreateMandate()), new AgentCheckoutUpdate { Lines = [new AgentCheckoutLineInput { ItemId = "SKU-A", Quantity = 3 }] }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AgentCheckoutFailure.InvalidState, result.Failure);
        Assert.Equal(0, _payments);
        _checkouts.Verify(store => store.UpdateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(CheckoutCompletionStatus.AlreadyCompleted, AgentCheckoutStatus.Completed)]
    [InlineData(CheckoutCompletionStatus.Pending, AgentCheckoutStatus.Expired)]
    [InlineData(CheckoutCompletionStatus.Canceled, AgentCheckoutStatus.Expired)]
    public async Task GetAsync_WhenTheTimeRanOut_SaysWhetherTheBuyerPaidMeanwhile(CheckoutCompletionStatus answer, AgentCheckoutStatus expected)
    {
        // Arrange
        _checkout.ExpiresUtc = _now.AddMinutes(-1);
        _engine.Setup(engine => engine.ExpireAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(new CheckoutCompletionResult { Status = answer });

        // Act
        await _service.GetAsync(Context(), CheckoutId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, _checkout.Status);
    }

    /// <summary>
    /// Issue 1794: the buyer paid from the hand-off page while the agent's cancel waited for the store checkout. The engine
    /// says so, and the agent isn't told that a paid order was canceled. While it is being paid, the copy read before is old:
    /// it isn't saved over what the payment did.
    /// </summary>
    [Theory]
    [InlineData(CheckoutCompletionStatus.AlreadyCompleted, CheckoutSessionStatus.Completed, AgentCheckoutStatus.Completed, AgentCheckoutFailure.InvalidState)]
    [InlineData(CheckoutCompletionStatus.Pending, CheckoutSessionStatus.Pending, AgentCheckoutStatus.ReadyForComplete, AgentCheckoutFailure.Busy)]
    [InlineData(CheckoutCompletionStatus.Canceled, CheckoutSessionStatus.Canceled, AgentCheckoutStatus.Canceled, null)]
    public async Task CancelAsync_AnswersWhatBecameOfTheStoreCheckout(CheckoutCompletionStatus answer, CheckoutSessionStatus stored, AgentCheckoutStatus expected, AgentCheckoutFailure? failure)
    {
        // Arrange
        _engine.Setup(engine => engine.CancelAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => _storeCheckout.Status = stored)
            .ReturnsAsync(new CheckoutCompletionResult { Status = answer });

        // Act
        var result = await _service.CancelAsync(Context(), CheckoutId, intentTrace: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, _checkout.Status);
        Assert.Equal(failure, result.Failure);
        _storeCheckouts.Verify(store => store.SaveAsync(It.IsAny<CheckoutSession>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompleteAsync_WithAMandateForAnotherCheckout_IsRefusedBeforePaying()
    {
        // Act
        var result = await _service.CompleteAsync(Context(), CheckoutId, Payment(CreateMandate(checkoutId: "chk_other")), update: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AgentCheckoutFailure.Refused, result.Failure);
        Assert.Equal(0, _payments);
    }

    [Fact]
    public async Task CompleteAsync_FinishingDelegatedThreeDSecure_WithoutTheMandate_IsRefused()
    {
        // Arrange: the first complete passes the gate and the bank asks for 3-D Secure.
        var first = await _service.CompleteAsync(Context(), CheckoutId, Payment(CreateMandate()), update: null, TestContext.Current.CancellationToken);

        Assert.Equal(AgentCheckoutStatus.AuthenticationRequired, first.View.Status);

        // Act: the agent finishes with the 3-D Secure result and no mandate.
        var result = await _service.CompleteAsync(Context(), CheckoutId, Payment(mandate: null, authenticated: true), update: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AgentCheckoutFailure.Refused, result.Failure);
        Assert.Equal(1, _payments);
        Assert.NotEqual(AgentCheckoutStatus.Completed, _checkout.Status);
    }

    [Fact]
    public async Task CompleteAsync_FinishingDelegatedThreeDSecure_WithTheMandate_PaysAndKeepsItForTheReceipt()
    {
        // Arrange
        var mandate = CreateMandate();

        await _service.CompleteAsync(Context(), CheckoutId, Payment(mandate), update: null, TestContext.Current.CancellationToken);

        // Act
        var result = await _service.CompleteAsync(Context(), CheckoutId, Payment(mandate, authenticated: true), update: null, TestContext.Current.CancellationToken);

        // Assert: the gate verified the mandate in this request, so the AP2 extension stores it with the receipt.
        Assert.True(result.Succeeded);
        Assert.Equal(2, _payments);
        Assert.Equal(AgentCheckoutStatus.Completed, _checkout.Status);
        Assert.Equal(mandate, _gate.VerifiedMandate);
    }

    [Fact]
    public async Task CompleteAsync_AfterTheBuyerChangedWhile3DSecureWasPending_IsRefused()
    {
        // Arrange: approved for buyer@example.com; while 3-D Secure is pending the agent changes the e-mail the goods
        // (with no shipping) are delivered to. The update drops the pending request, so the next complete is a new one.
        var mandate = CreateMandate();

        await _service.CompleteAsync(Context(), CheckoutId, Payment(mandate), update: null, TestContext.Current.CancellationToken);
        await _service.UpdateAsync(Context(), CheckoutId, new AgentCheckoutUpdate { Buyer = new AgentBuyer { Email = "someone-else@example.com" } }, TestContext.Current.CancellationToken);

        // Act
        var result = await _service.CompleteAsync(Context(), CheckoutId, Payment(mandate, authenticated: true), update: null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AgentCheckoutFailure.Refused, result.Failure);
        Assert.Equal(1, _payments);
    }

    /// <summary>
    /// Issue 1798, item 1: a payment that ended after it was begun leaves the checkout open, which the engine answers as
    /// blocked on the payment step. The agent hears that the payment failed, as it does when the checkout itself fails, and is
    /// no longer sent to the page of a payment that is over.
    /// </summary>
    [Fact]
    public async Task GetAsync_WhenThePaymentWasDeclinedAndTheCheckoutStaysOpen_TellsTheAgent()
    {
        // Arrange
        _storeCheckout.Status = CheckoutSessionStatus.AwaitingProvider;
        _checkout.EscalationUrl = "https://bank.example.com/approve";
        _engine.Setup(engine => engine.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Blocked, BlockingStepKey = CheckoutConstants.PaymentStepKey, ErrorMessage = "The payment was declined." });

        // Act
        await _service.GetAsync(Context(), CheckoutId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(_checkout.EscalationUrl);
        Assert.Equal((AgentMessageCodes.PaymentFailed, "The payment was declined."), (_checkout.PaymentMessage?.Code, _checkout.PaymentMessage?.Content));
    }

    /// <summary>
    /// The buyer's own page, or the sweep, can hear of the decline first. It puts the checkout back to where it waits for its
    /// buyer, so the agent's next read finds a checkout that isn't being paid, and must still let go of the bank's page.
    /// </summary>
    [Fact]
    public async Task GetAsync_WhenSomebodyElseHeardOfTheDeclineFirst_StillTellsTheAgent()
    {
        // Arrange
        _storeCheckout.Status = CheckoutSessionStatus.Pending;
        _checkout.EscalationUrl = "https://bank.example.com/approve";
        _engine.Setup(engine => engine.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Blocked, BlockingStepKey = CheckoutConstants.PaymentStepKey, ErrorMessage = "The payment was declined." });

        // Act
        await _service.GetAsync(Context(), CheckoutId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(_checkout.EscalationUrl);
        Assert.Equal((AgentMessageCodes.PaymentFailed, "The payment was declined."), (_checkout.PaymentMessage?.Code, _checkout.PaymentMessage?.Content));
    }

    /// <summary>
    /// An open checkout that no bank was asked about isn't asked about either: a plain read makes no call to the provider, and
    /// one whose agent runs 3-D Secure itself keeps what the agent was asked to do.
    /// </summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("https://store.example.com/agentic-commerce/continue/token", false)]
    [InlineData("https://bank.example.com/approve", true)]
    public async Task GetAsync_OfAnOpenCheckoutThatWaitsForNoBank_AsksNobody(string link, bool authenticates)
    {
        // Arrange
        _storeCheckout.Status = CheckoutSessionStatus.Pending;
        _checkout.EscalationUrl = link;
        _checkout.Authentication = authenticates ? new AgentPendingAuthentication() : null;

        // Act
        await _service.GetAsync(Context(), CheckoutId, TestContext.Current.CancellationToken);

        // Assert
        _engine.Verify(engine => engine.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(link, _checkout.EscalationUrl);
    }

    /// <summary>
    /// The bank asked for 3-D Secure again after the agent's result, so the buyer was sent to the store's own checkout to
    /// approve the payment. That attempt is over, but the checkout is open and waits for them there: a status read leaves the
    /// link and what the agent was told as they are.
    /// </summary>
    [Fact]
    public async Task GetAsync_WhileTheBuyerWasSentToTheStoresCheckout_LeavesThemThere()
    {
        // Arrange
        _engine.Setup(engine => engine.BeginPaymentAsync(It.IsAny<string>(), It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentBeginOutcome { Declined = true, RequiresAuthentication = true });
        var mandate = CreateMandate();
        await _service.CompleteAsync(Context(), CheckoutId, Payment(mandate), update: null, TestContext.Current.CancellationToken);
        await _service.CompleteAsync(Context(), CheckoutId, Payment(mandate, authenticated: true), update: null, TestContext.Current.CancellationToken);

        // Read again by a request on another address of the store, or by the task that expires checkouts.
        var link = _checkout.EscalationUrl = _checkout.EscalationUrl?.Replace("store.example.com", "www.store.example.com", StringComparison.Ordinal);

        _storeCheckout.Status = CheckoutSessionStatus.AwaitingProvider;
        _engine.Setup(engine => engine.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Blocked, BlockingStepKey = CheckoutConstants.PaymentStepKey, ErrorMessage = "The payment was declined." });

        // Act
        await _service.GetAsync(Context(), CheckoutId, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(link);
        Assert.Equal((link, AgentMessageCodes.Requires3ds), (_checkout.EscalationUrl, _checkout.PaymentMessage?.Code));
    }

    /// <summary>
    /// A step the buyer still has to finish on the store's page isn't a failed payment: the buyer keeps the link to it.
    /// </summary>
    [Fact]
    public async Task AStatusRead_WhenAStepIsMissing_KeepsTheLinkToTheStoresPage()
    {
        // Arrange
        _storeCheckout.Status = CheckoutSessionStatus.AwaitingProvider;
        _checkout.EscalationUrl = "https://bank.example.com/approve";
        _engine.Setup(engine => engine.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Blocked, BlockingStepKey = "shipping" });

        // Act
        await _service.GetAsync(Context(), CheckoutId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("https://bank.example.com/approve", _checkout.EscalationUrl);
        Assert.Null(_checkout.PaymentMessage);
    }

    private AgentCheckoutContext Context()
        => new()
        {
            PlatformId = "platform-1",
            Protocol = AgenticCommerceConstants.Protocols.Ucp,
            ProtocolVersion = Version,
            PlatformProfile = new JsonObject { ["keys"] = new JsonArray(Ap2TestMandates.PublicOf(_userKey).ToJson()) },
        };

    private static AgentPayment Payment(string mandate, bool authenticated = false)
    {
        var payment = new AgentPayment
        {
            HandlerId = "card",
            Brand = "visa",
            Authentication = authenticated ? ThreeDSecureResultTests.Authenticated() : null,
        };

        if (mandate is not null)
        {
            payment.Properties[Ap2CheckoutExtension.MandateProperty] = mandate;
        }

        return payment;
    }

    // The buyer's mandate over the checkout the store signed: two of SKU-A for 10.00, for buyer@example.com.
    private string CreateMandate(string checkoutId = CheckoutId)
    {
        var approved = Ap2TestMandates.SampleCheckout();

        approved["id"] = checkoutId;
        approved["buyer"] = new JsonObject { ["email"] = "buyer@example.com" };

        var open = Ap2TestMandates.CreateOpenMandate(_userKey, _agentKey);

        return Ap2TestMandates.PresentClosedMandate(open, _agentKey, Ap2TestMandates.CreateCheckoutJwt(approved, _merchantKey));
    }

    private AgentCheckoutService CreateService()
    {
        var orders = new Mock<IOrderStore>();
        var items = new Mock<IAgentItemResolver>();
        var handler = new Mock<IAgentPaymentHandler>();
        var provider = new Mock<ICheckoutPaymentProvider>();
        var providers = new Mock<ICheckoutPaymentProviderResolver>();
        var site = new SiteSettings();
        var siteService = new Mock<ISiteService>();
        var order = new Order
        {
            ItemId = "order-1",
            Currency = "USD",
            Lines = [new OrderLine { LineId = "li_1", ContentItemId = "product-a", Sku = "SKU-A", Title = "Widget", Quantity = 2, UnitPrice = 5m }],
            Subtotal = 10m,
            Total = 10m,
        };

        _checkouts.Setup(s => s.FindByIdAsync(CheckoutId, It.IsAny<CancellationToken>())).ReturnsAsync(_checkout);
        _storeCheckouts.Setup(s => s.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(_storeCheckout);
        orders.Setup(s => s.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);
        items.Setup(s => s.GetItemId(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns("SKU-A");
        handler.Setup(h => h.DescribeAsync(It.IsAny<AgentPaymentHandlerContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(new AgentPaymentHandlerDescriptor { Id = "card", Name = "card" });
        handler.Setup(h => h.PrepareAsync(It.IsAny<AgentPaymentHandlerContext>(), It.IsAny<AgentPayment>(), It.IsAny<CancellationToken>())).ReturnsAsync(new AgentPaymentPreparation { Succeeded = true, ProviderKey = "stripe" });
        provider.Setup(p => p.Capabilities).Returns(new PaymentProviderCapabilities { AcceptsExternalAuthentication = true });
        providers.Setup(p => p.GetProvider("stripe")).Returns(provider.Object);
        site.Put(new AgenticCommerceSettings
        {
            EnableDelegatedAuthentication = true,
            AcquirerBin = "424242",
            AcquirerCountry = "us",
            AcquirerMerchantId = "acq_merchant_1",
            AuthenticationMerchantName = "Example Store",
        });
        siteService.Setup(s => s.GetSiteSettingsAsync()).ReturnsAsync(site);

        var httpContext = new DefaultHttpContext();

        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("store.example.com");

        return new AgentCheckoutService(
            _checkouts.Object,
            _storeCheckouts.Object,
            _engine.Object,
            Mock.Of<ICartService>(),
            Mock.Of<IOrderService>(),
            orders.Object,
            [],
            [],
            new AgentCheckoutSteps([], [], new PassThroughLocalizer()),
            [handler.Object],
            [_gate],
            providers.Object,
            items.Object,
            siteService.Object,
            new AgentSiteUrls(new HttpContextAccessor { HttpContext = httpContext }, siteService.Object, new SignedTokenService(new EphemeralDataProtectionProvider(), new TestClock(_now))),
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
