using System.Reflection;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Api;
using CrestApps.OrchardCore.Checkout.Controllers;
using CrestApps.OrchardCore.Checkout.Core.Api;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Drivers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Checkout.ViewModels;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Locking;
using OrchardCore.Modules;
using static CrestApps.OrchardCore.Tests.Throttling.LimitedRequests;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The limit on wrong discount codes (#1798). Behind a proxy whose forwarded address no one applied, every visitor has the
/// proxy's address: counted by it, one guest's ten wrong codes kept every other guest's right code off their checkout.
/// </summary>
public sealed class CouponCodeSharedNetworkTests
{
    private const string TooMany = "Too many codes were tried. Wait a few minutes, then try again.";
    private const string NotRecognized = "That code is not recognized.";

    private readonly IAttemptLimiter _limiter = CreateLimiter(new Startup(new ShellConfiguration()));
    private readonly LocalLock _locks = new(NullLogger<LocalLock>.Instance);

    /// <summary>
    /// The three ways to try a code: the box on the Payment step, the commerce API, and a discount link.
    /// </summary>
    public enum Way
    {
        Form,
        Api,
        Link,
    }

    [Theory]
    [InlineData(Way.Form, UnappliedProxy)]
    [InlineData(Way.Form, SocketProxy)]
    [InlineData(Way.Api, UnappliedProxy)]
    [InlineData(Way.Api, SocketProxy)]
    public async Task OneGuestsWrongCodes_DontStopAnotherGuest_BehindAProxyNoOneApplied(Way way, string proxy)
    {
        // Act
        var own = await TryManyAsync(11, _ => TryAsync(way, proxy, "checkout-a"));
        var other = await TryAsync(way, proxy, "checkout-b");

        // Assert: the guest is still held to ten, by their checkout.
        Assert.All(own.Take(10), answer => Assert.Equal(NotRecognized, answer));
        Assert.Equal(TooMany, own[^1]);
        Assert.Equal(NotRecognized, other);
    }

    [Theory]
    [InlineData(Way.Form, UnappliedProxy)]
    [InlineData(Way.Form, SocketProxy)]
    [InlineData(Way.Api, UnappliedProxy)]
    [InlineData(Way.Link, UnappliedProxy)]
    [InlineData(Way.Link, SocketProxy)]
    public async Task TheGuestsBehindSuchAProxy_AreRefused_OnceTogetherTheyTriedAHundredWrongCodes(Way way, string proxy)
    {
        // Act: a new checkout for every code, as a script that keeps no cookies has.
        var answers = await TryManyAsync(101, i => TryAsync(way, proxy, "checkout-" + i));
        var otherAddress = await TryAsync(way, OtherPrivateAddress, "checkout-x");

        // Assert: somebody at another private address has a limit of their own.
        Assert.All(answers.Take(100), answer => Assert.Equal(NotRecognized, answer));
        Assert.Equal(TooMany, answers[^1]);
        Assert.Equal(NotRecognized, otherAddress);
    }

    [Fact]
    public async Task ASignedInCustomerBehindSuchAProxy_IsHeldToTen_WhateverCheckoutTheyUse()
    {
        // Act
        var own = await TryManyAsync(11, i => TryAsync(Way.Form, UnappliedProxy, "checkout-" + i, "ana"));
        var otherCustomer = await TryAsync(Way.Form, UnappliedProxy, "checkout-x", "ben");
        var otherAddress = await TryAsync(Way.Form, OtherPrivateAddress, "checkout-0", "ana");

        // Assert: each address still has its own ten.
        Assert.All(own.Take(10), answer => Assert.Equal(NotRecognized, answer));
        Assert.Equal(TooMany, own[^1]);
        Assert.Equal(NotRecognized, otherCustomer);
        Assert.Equal(NotRecognized, otherAddress);
    }

    [Theory]
    [InlineData(Way.Form)]
    [InlineData(Way.Api)]
    [InlineData(Way.Link)]
    public async Task AVisitorWithAnAddressOfTheirOwn_IsHeldToTen_WhateverCheckoutOrAccountTheyUse(Way way)
    {
        // Act
        var own = await TryManyAsync(10, i => TryAsync(way, PublicAddress, "checkout-" + i));
        var again = await TryAsync(way, PublicAddress, "checkout-x");
        var signedIn = await TryAsync(way, PublicAddress, "checkout-y", "ana");

        // Assert
        Assert.All(own, answer => Assert.Equal(NotRecognized, answer));
        Assert.Equal(TooMany, again);
        Assert.Equal(TooMany, signedIn);
    }

    private static async Task<List<string>> TryManyAsync(int count, Func<int, Task<string>> tryAsync)
    {
        var answers = new List<string>();

        for (var i = 0; i < count; i++)
        {
            answers.Add(await tryAsync(i));
        }

        return answers;
    }

    // Tries a code no coupon has and returns what the visitor is told.
    private async Task<string> TryAsync(Way way, string address, string checkoutId, string userName = null)
    {
        var httpContext = Create(address, userName);
        var coupons = CreateCoupons();
        var session = new CheckoutSession
        {
            SessionId = checkoutId,
            Currency = "USD",
            CurrentStep = CheckoutConstants.PaymentStepKey,
            Steps = [new CheckoutFlowStep { Key = CheckoutConstants.PaymentStepKey }],
        };

        if (way == Way.Form)
        {
            var context = PostedFormUpdateModel.CreateContext(new CouponViewModel { Code = "WRONG" });
            await new CouponCheckoutFlowDisplayDriver(coupons, new HttpContextAccessor { HttpContext = httpContext }).UpdateAsync(new CheckoutFlow(session), context);

            return context.Updater.ModelState.Values.SelectMany(entry => entry.Errors).Single().ErrorMessage;
        }

        if (way == Way.Api)
        {
            var store = new Mock<ICheckoutSessionStore>();
            store.Setup(value => value.GetAsync(checkoutId, It.IsAny<CheckoutSessionStatus>(), It.IsAny<CancellationToken>())).ReturnsAsync(session);

            var apply = typeof(CheckoutApiEndpoints).GetMethod("ApplyCodeAsync", BindingFlags.NonPublic | BindingFlags.Static);
            var result = await (Task<Results<Ok<ApiCheckout>, ValidationProblem, ProblemHttpResult>>)apply.Invoke(null, [checkoutId, new ApiCodeRequest { Code = "WRONG" }, httpContext, store.Object, coupons]);

            return Assert.IsType<ValidationProblem>(result.Result).ProblemDetails.Errors["code"].Single();
        }

        var notices = new List<string>();
        var notifier = new Mock<INotifier>();
        notifier.Setup(value => value.AddAsync(It.IsAny<NotifyType>(), It.IsAny<LocalizedHtmlString>()))
            .Callback<NotifyType, LocalizedHtmlString>((_, message) => notices.Add(message.Value))
            .Returns(ValueTask.CompletedTask);

        var controller = new DiscountLinkController(coupons, new SignedTokenService(new EphemeralDataProtectionProvider(), new Clock()), notifier.Object, Mock.Of<IClock>(), new EchoHtmlLocalizer<DiscountLinkController>())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            Url = Mock.Of<IUrlHelper>(helper => helper.Content(It.IsAny<string>()) == "/"),
        };
        await controller.Apply("WRONG", redirect: null);

        return notices.Single() == TooMany ? TooMany : NotRecognized;
    }

    // The scope evaluator and invoice builder aren't reached by a code that isn't found.
    private CheckoutCouponService CreateCoupons()
        => new(
            Mock.Of<ICouponStore>(),
            (CouponScopeEvaluator)RuntimeHelpers.GetUninitializedObject(typeof(CouponScopeEvaluator)),
            Mock.Of<ICouponRedemptionService>(),
            _limiter,
            (CheckoutInvoiceBuilder)RuntimeHelpers.GetUninitializedObject(typeof(CheckoutInvoiceBuilder)),
            new Clock(),
            _locks,
            RecipeRoundTrip.Localizer<CheckoutCouponService>());
}
