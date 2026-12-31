using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Controllers;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Customers;
using CrestApps.OrchardCore.Customers.Controllers;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using static CrestApps.OrchardCore.Tests.Throttling.LimitedRequests;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The code a discount link or a referral link keeps in the browser, and the checkouts it is put on (#1798).
/// </summary>
public sealed class DiscountLinkCodeTests : IDisposable
{
    private readonly Mock<IClock> _clock = new();
    private readonly Mock<ICouponStore> _coupons = new();
    private readonly ServiceProvider _services;
    private DateTime _now = DateTime.UtcNow;
    private int _checkouts;
    private DefaultHttpContext _lastStart;

    public DiscountLinkCodeTests()
    {
        var spring = new Coupon { ItemId = "c1", Code = "SPRING", IsEnabled = true };

        _clock.Setup(clock => clock.UtcNow).Returns(() => _now);
        _coupons.Setup(store => store.GetByCodeAsync(It.Is<string>(code => string.Equals(code, "SPRING", StringComparison.OrdinalIgnoreCase)), It.IsAny<CancellationToken>())).ReturnsAsync(spring);
        _coupons.Setup(store => store.FindByIdAsync("c1", It.IsAny<CancellationToken>())).ReturnsAsync(spring);
        _coupons.Setup(store => store.GenerateCodesAsync(spring, 1, "REF-", 1, It.IsAny<CancellationToken>())).ReturnsAsync([new CouponCode { Code = "REF-ABCD2345" }]);

        var profiles = new Mock<IReferralStore>();
        profiles.Setup(store => store.FindByCodeAsync("ANA23456", It.IsAny<CancellationToken>())).ReturnsAsync(new ReferralProfile { Code = "ANA23456", CustomerId = "ana" });
        var customers = new Mock<ICustomerStore>();
        customers.Setup(store => store.FindByIdAsync("ana", It.IsAny<CancellationToken>())).ReturnsAsync(new Customer { ItemId = "ana", FirstName = "Ana" });
        var site = new SiteSettings();
        site.Put(new ReferralSettings { FriendCouponId = "c1" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        // The limits of both features.
        var features = new ServiceCollection();
        new CrestApps.OrchardCore.Checkout.Startup(new ShellConfiguration()).ConfigureServices(features);
        new ReferralsStartup().ConfigureServices(features);
        using var limits = features.BuildServiceProvider();

        _services = new ServiceCollection()
            .AddSingleton(_clock.Object)
            .AddSingleton(_coupons.Object)
            .AddSingleton(profiles.Object)
            .AddSingleton(customers.Object)
            .AddSingleton(siteService.Object)
            .AddSingleton(Mock.Of<INotifier>())
            .AddSingleton(Mock.Of<ICouponRedemptionService>())
            .AddSingleton<IAttemptLimiter>(CreateLimiter(limits.GetRequiredService<IOptions<AttemptLimitOptions>>()))
            .AddSingleton<IDistributedLock>(new LocalLock(NullLogger<LocalLock>.Instance))
            .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider())
            .AddSingleton<SignedTokenService>()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddSingleton<IHtmlLocalizer<DiscountLinkController>>(new EchoHtmlLocalizer<DiscountLinkController>())
            .AddSingleton<IHtmlLocalizer<ReferralController>>(new EchoHtmlLocalizer<ReferralController>())
            .AddSingleton(RecipeRoundTrip.Localizer<CheckoutCouponService>())
            // Finding a code reaches neither the scope evaluator nor the invoice builder.
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<CheckoutCouponService>(
                provider,
                (CouponScopeEvaluator)RuntimeHelpers.GetUninitializedObject(typeof(CouponScopeEvaluator)),
                (CheckoutInvoiceBuilder)RuntimeHelpers.GetUninitializedObject(typeof(CheckoutInvoiceBuilder))))
            .BuildServiceProvider();
    }

    [Fact]
    public async Task TheCodeOfALink_IsPutOnEachNewCheckout()
    {
        var kept = await OpenDiscountLinkAsync(PublicAddress, "spring");

        Assert.Equal(["SPRING"], await StartCheckoutAsync(PublicAddress, kept));
        Assert.Equal(["SPRING"], await StartCheckoutAsync(PublicAddress, kept));
        Assert.Empty(await StartCheckoutAsync(PublicAddress, kept, settlesBalance: true));
    }

    [Fact]
    public async Task TheCodeOfAReferralLink_IsPutOnEachNewCheckout()
    {
        var httpContext = Create(PublicAddress);
        await CreateController<ReferralController>(httpContext).Index("ANA23456");
        var kept = GetKept(httpContext);

        Assert.Equal(["REF-ABCD2345"], await StartCheckoutAsync(PublicAddress, kept));

        // The referral itself is remembered for as long.
        _now = _now.AddDays(29);
        Assert.Equal(["REF-ABCD2345"], await StartCheckoutAsync(PublicAddress, kept));
    }

    [Fact]
    public async Task TheCodeOfALink_IsPutOnACheckout_WhileTheNetworkIsRefusedForWrongCodes()
    {
        var kept = await OpenDiscountLinkAsync(PublicAddress, "SPRING");

        for (var i = 0; i < 10; i++)
        {
            await OpenDiscountLinkAsync(PublicAddress, "WRONG" + i);
        }

        Assert.Null(await OpenDiscountLinkAsync(PublicAddress, "SPRING"));
        Assert.Equal(["SPRING"], await StartCheckoutAsync(PublicAddress, kept));
    }

    [Fact]
    public async Task TheCodeOfALink_IsKeptForAWeek()
    {
        var kept = await OpenDiscountLinkAsync(PublicAddress, "SPRING");

        _now = _now.AddDays(6);
        Assert.Equal(["SPRING"], await StartCheckoutAsync(PublicAddress, kept));

        _now = _now.AddDays(1);
        Assert.Empty(await StartCheckoutAsync(PublicAddress, kept));
    }

    [Fact]
    public async Task ACodeKeptBeforeCodesWereSigned_IsPutOnTheCheckout()
        => Assert.Equal(["SPRING"], await StartCheckoutAsync(PublicAddress, "SPRING"));

    [Theory]
    [InlineData(PublicAddress, 10)]
    [InlineData(UnappliedProxy, 100)]
    [InlineData(SocketProxy, 100)]
    public async Task ACodeThatIsntSigned_CountsAsATypedOne(string address, int limit)
    {
        for (var i = 0; i < limit; i++)
        {
            Assert.Empty(await StartCheckoutAsync(address, "WRONG" + i));
        }

        Assert.Empty(await StartCheckoutAsync(address, "SPRING"));

        // The limit is that of the code box and of the link.
        Assert.Null(await OpenDiscountLinkAsync(address, "SPRING"));
    }

    [Theory]
    [InlineData("", "/")]
    [InlineData("/store", "/store")]
    public async Task ACodeThatIsntSigned_IsForgotten_WhenNoCouponHasIt(string pathBase, string path)
    {
        // A coupon that is gone: the browser of an honest buyer counts once, not with every checkout they start.
        Assert.Empty(await StartCheckoutAsync(PublicAddress, "GONE", pathBase: pathBase));

        var forgotten = Assert.Single(GetCookies());
        Assert.Equal(CheckoutConstants.DiscountLinkCookieName, forgotten.Name.Value);
        Assert.Equal(path, forgotten.Path.Value);
        Assert.True(forgotten.Expires < DateTimeOffset.UtcNow);

        // A code that a coupon has stays, and so does any code while the network is refused: it wasn't looked up.
        Assert.Equal(["SPRING"], await StartCheckoutAsync(PublicAddress, "SPRING", pathBase: pathBase));
        Assert.Empty(GetCookies());

        for (var i = 0; i < 9; i++)
        {
            await OpenDiscountLinkAsync(PublicAddress, "WRONG" + i);
        }

        Assert.Empty(await StartCheckoutAsync(PublicAddress, "SPRING", pathBase: pathBase));
        Assert.Empty(GetCookies());
    }

    [Fact]
    public async Task AValueThatIsntACode_IsIgnored_AndCountsNothing()
    {
        var kept = await OpenDiscountLinkAsync(PublicAddress, "SPRING");
        var altered = kept[..^4] + (kept.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA");

        for (var i = 0; i < 11; i++)
        {
            Assert.Empty(await StartCheckoutAsync(PublicAddress, altered));
            Assert.Empty(await StartCheckoutAsync(PublicAddress, new string('A', 65)));
            Assert.Empty(await StartCheckoutAsync(PublicAddress, " "));
            Assert.Empty(await StartCheckoutAsync(PublicAddress, null));
        }

        Assert.NotNull(await OpenDiscountLinkAsync(PublicAddress, "SPRING"));
    }

    public void Dispose()
        => _services.Dispose();

    // Opens a discount link and returns what the browser keeps, or null when it keeps nothing.
    private async Task<string> OpenDiscountLinkAsync(string address, string code)
    {
        var httpContext = Create(address);
        await CreateController<DiscountLinkController>(httpContext).Apply(code, redirect: null);

        return GetKept(httpContext);
    }

    // Starts a checkout in a browser that keeps a value, and returns the codes on it.
    private async Task<IReadOnlyList<string>> StartCheckoutAsync(string address, string kept, bool settlesBalance = false, string pathBase = "")
    {
        var httpContext = Create(address);
        httpContext.Request.PathBase = pathBase;
        _lastStart = httpContext;

        if (kept is not null)
        {
            httpContext.Request.Headers.Cookie = CheckoutConstants.DiscountLinkCookieName + "=" + kept;
        }

        _services.GetRequiredService<IHttpContextAccessor>().HttpContext = httpContext;

        var session = new CheckoutSession { SessionId = "checkout-" + ++_checkouts, Currency = "USD", SettlesExistingBalance = settlesBalance };
        await ActivatorUtilities.CreateInstance<DiscountLinkCheckoutHandler>(_services).ActivatingAsync(new CheckoutFlowActivatingContext(session));

        return CheckoutCouponService.GetCodes(new CheckoutFlow(session));
    }

    private TController CreateController<TController>(DefaultHttpContext httpContext)
        where TController : Controller
    {
        var controller = ActivatorUtilities.CreateInstance<TController>(_services);
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.Url = Mock.Of<IUrlHelper>(helper => helper.Content(It.IsAny<string>()) == "/");

        return controller;
    }

    // The cookies the answer to the last checkout start sets.
    private IList<SetCookieHeaderValue> GetCookies()
        => SetCookieHeaderValue.ParseList([.. _lastStart.Response.Headers.SetCookie]);

    private static string GetKept(DefaultHttpContext httpContext)
        => SetCookieHeaderValue.ParseList([.. httpContext.Response.Headers.SetCookie])
            .SingleOrDefault(cookie => cookie.Name == CheckoutConstants.DiscountLinkCookieName)?.Value.Value;
}
