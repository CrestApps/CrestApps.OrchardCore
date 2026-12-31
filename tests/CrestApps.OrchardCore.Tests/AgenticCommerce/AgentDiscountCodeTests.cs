using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// Issue 1798: every request for an agent's checkout, a poll included, applied its discount codes again, so one wrong
/// code was looked up and counted on each of them. Ten polls blocked the buyer's codes, a right one included. The codes
/// go through the real coupon service and attempt limiter.
/// </summary>
public sealed class AgentDiscountCodeTests
{
    private const string CheckoutId = "chk_test";
    private const string NotRecognized = "That code is not recognized.";
    private const string StillNotRecognized = "That code is not recognized. To try it again, take it off the checkout and add it again.";

    private static readonly DateTime _now = new(2026, 11, 16, 12, 0, 0, DateTimeKind.Utc);
    private static readonly AgentCheckoutContext _context = new() { PlatformId = "platform-1", Protocol = "ucp" };

    private readonly List<string> _lookups = [];
    private readonly AgentCheckout _checkout;
    private readonly AgentCheckoutService _service;

    public AgentDiscountCodeTests()
    {
        _checkout = new AgentCheckout
        {
            ItemId = CheckoutId,
            PlatformId = "platform-1",
            Protocol = "ucp",
            Currency = "USD",
            Lines = [new AgentCheckoutLineInput { ItemId = "SKU-A", Quantity = 1 }],
            CheckoutSessionId = "session-1",
            OrderId = "order-1",
            ExpiresUtc = _now.AddHours(1),
        };
        _checkout.AppliedLines = AgentCheckoutService.Fingerprint(_checkout.Lines);
        _service = CreateService();
    }

    [Fact]
    public async Task AWrongCode_IsLookedUpAndCountedOnce_HoweverOftenTheCheckoutIsRead()
    {
        // Arrange
        await UpdateAsync("WRONG");

        // Act: more reads than the ten wrong codes a buyer may try.
        for (var i = 0; i < 11; i++)
        {
            // Assert: each answer still says so, and how to have it looked up again.
            Assert.Equal([(AgentCheckoutFields.DiscountCode(0), StillNotRecognized)], Refusals(await _service.GetAsync(_context, CheckoutId, TestContext.Current.CancellationToken)));
        }

        // A new code is looked up, not refused for too many tries.
        Assert.Equal([(AgentCheckoutFields.DiscountCode(0), NotRecognized)], Refusals(await UpdateAsync("ANOTHER")));
        Assert.Equal(["WRONG", "ANOTHER"], _lookups);
    }

    [Fact]
    public async Task AWrongCode_KeepsItsPlaceAmongTheOthers_AndIsNotLookedUpAgainWhenOneIsAdded()
    {
        // Arrange
        await UpdateAsync("WRONG");

        // Act: an agent sends every code with each change, in any case and order.
        var result = await UpdateAsync("ANOTHER", "wrong");

        // Assert
        Assert.Equal([(AgentCheckoutFields.DiscountCode(0), NotRecognized), (AgentCheckoutFields.DiscountCode(1), StillNotRecognized)], Refusals(result));
        Assert.Equal(["WRONG", "ANOTHER"], _lookups);
    }

    [Fact]
    public async Task AWrongCodeTakenOffAndGivenAgain_IsLookedUpAndCountedAgain()
    {
        // Arrange
        await UpdateAsync("WRONG");
        await UpdateAsync();

        // Act
        var result = await UpdateAsync("WRONG");

        // Assert
        Assert.Equal([(AgentCheckoutFields.DiscountCode(0), NotRecognized)], Refusals(result));
        Assert.Equal(["WRONG", "WRONG"], _lookups);
    }

    [Fact]
    public async Task DifferentWrongCodes_AreStillStoppedAtTheLimit()
    {
        // Arrange: remembering a wrong code gives a guesser no more tries.
        for (var i = 0; i < 10; i++)
        {
            await UpdateAsync("WRONG" + i);
        }

        // Act
        var result = await UpdateAsync("WRONG10");

        // Assert: the refused code wasn't looked up, and isn't remembered as a wrong one.
        Assert.StartsWith("Too many codes were tried.", Assert.Single(Refusals(result)).Message);
        Assert.Equal(10, _lookups.Count);
    }

    private Task<AgentCheckoutResult> UpdateAsync(params string[] codes)
        => _service.UpdateAsync(_context, CheckoutId, new AgentCheckoutUpdate { DiscountCodes = [.. codes] }, TestContext.Current.CancellationToken);

    private static (string Field, string Message)[] Refusals(AgentCheckoutResult result)
        => [.. result.View.Messages
            .Where(message => message.Code == AgentMessageCodes.DiscountCodeInvalid)
            .Select(message => (message.Field, message.Content))];

    private AgentCheckoutService CreateService()
    {
        var store = new Mock<IAgentCheckoutStore>();
        var sessions = new Mock<ICheckoutSessionStore>();
        var orders = new Mock<IOrderStore>();
        var couponStore = new Mock<ICouponStore>();
        var siteService = new Mock<ISiteService>();
        var clock = new TestClock(_now);
        var options = new AttemptLimitOptions();

        store.Setup(s => s.FindByIdAsync(CheckoutId, It.IsAny<CancellationToken>())).ReturnsAsync(_checkout);
        sessions.Setup(s => s.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, Currency = "USD" });
        orders.Setup(s => s.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Order { ItemId = "order-1", Currency = "USD" });
        couponStore.Setup(s => s.GetByCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string code, CancellationToken _) => _lookups.Add(code))
            .ReturnsAsync((Coupon)null);
        siteService.Setup(s => s.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings());
        options.AddPolicy(CheckoutConstants.AttemptPolicies.CouponCode, 10, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10));
        options.AddPolicy(CheckoutConstants.AttemptPolicies.CouponCodeAgentPlatform, 100, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10));

        var coupons = new CheckoutCouponService(
            couponStore.Object,
            // The scope evaluator and invoice builder aren't reached by a code that isn't found.
            (CouponScopeEvaluator)RuntimeHelpers.GetUninitializedObject(typeof(CouponScopeEvaluator)),
            Mock.Of<ICouponRedemptionService>(),
            TestAttemptLimiters.Create(options),
            (CheckoutInvoiceBuilder)RuntimeHelpers.GetUninitializedObject(typeof(CheckoutInvoiceBuilder)),
            clock,
            new LocalLock(NullLogger<LocalLock>.Instance),
            new PassThroughStringLocalizer<CheckoutCouponService>());
        var localizer = new PassThroughStringLocalizer<AgentCheckoutService>();
        var httpContext = new DefaultHttpContext();

        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("store.example.com");

        return new AgentCheckoutService(
            store.Object,
            sessions.Object,
            Mock.Of<ICheckoutEngine>(),
            Mock.Of<ICartService>(),
            Mock.Of<IOrderService>(),
            orders.Object,
            [],
            [coupons],
            new AgentCheckoutSteps([], [], localizer),
            [],
            [],
            Mock.Of<ICheckoutPaymentProviderResolver>(),
            Mock.Of<IAgentItemResolver>(),
            siteService.Object,
            new AgentSiteUrls(new HttpContextAccessor { HttpContext = httpContext }, siteService.Object, new SignedTokenService(new EphemeralDataProtectionProvider(), clock)),
            new LocalLock(NullLogger<LocalLock>.Instance),
            Mock.Of<global::YesSql.ISession>(),
            clock,
            NullLogger<AgentCheckoutService>.Instance,
            localizer);
    }
}
