using System.Reflection;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Api;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.Api;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Drivers;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Modules;
using static CrestApps.OrchardCore.Tests.Throttling.LimitedRequests;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// The limit on wrong gift card codes (#1798). Behind a proxy whose forwarded address no one applied, every visitor has the
/// proxy's address: counted by it, one guest's five wrong codes kept every other guest from paying with a gift card for
/// half an hour.
/// </summary>
public sealed class GiftCardCodeSharedNetworkTests
{
    private const string TooMany = "Too many codes were tried. Wait a few minutes, then try again.";
    private const string NotRecognized = "That gift card code is not recognized.";

    private readonly IAttemptLimiter _limiter = CreateLimiter(new CrestApps.OrchardCore.Orders.Startup());
    private readonly LocalLock _locks = new(NullLogger<LocalLock>.Instance);

    [Theory]
    [InlineData(false, UnappliedProxy)]
    [InlineData(false, SocketProxy)]
    [InlineData(true, UnappliedProxy)]
    [InlineData(true, SocketProxy)]
    public async Task OneGuestsWrongCodes_DontStopAnotherGuest_BehindAProxyNoOneApplied(bool overTheApi, string proxy)
    {
        // Act
        var own = await TryManyAsync(6, _ => TryAsync(overTheApi, proxy, "checkout-a"));
        var other = await TryAsync(overTheApi, proxy, "checkout-b");

        // Assert: the guest is still held to five, by their checkout.
        Assert.All(own.Take(5), answer => Assert.Equal(NotRecognized, answer));
        Assert.Equal(TooMany, own[^1]);
        Assert.Equal(NotRecognized, other);
    }

    [Theory]
    [InlineData(false, UnappliedProxy)]
    [InlineData(false, SocketProxy)]
    [InlineData(true, UnappliedProxy)]
    public async Task TheGuestsBehindSuchAProxy_AreRefused_OnceTogetherTheyTriedFiftyWrongCodes(bool overTheApi, string proxy)
    {
        // Act: a new checkout for every code, as a script that keeps no cookies has.
        var answers = await TryManyAsync(51, i => TryAsync(overTheApi, proxy, "checkout-" + i));
        var otherAddress = await TryAsync(overTheApi, OtherPrivateAddress, "checkout-x");

        // Assert: somebody at another private address has a limit of their own.
        Assert.All(answers.Take(50), answer => Assert.Equal(NotRecognized, answer));
        Assert.Equal(TooMany, answers[^1]);
        Assert.Equal(NotRecognized, otherAddress);
    }

    [Fact]
    public async Task ASignedInCustomerBehindSuchAProxy_IsHeldToFive_WhateverCheckoutTheyUse()
    {
        // Act
        var own = await TryManyAsync(6, i => TryAsync(overTheApi: false, UnappliedProxy, "checkout-" + i, "ana"));
        var otherCustomer = await TryAsync(overTheApi: false, UnappliedProxy, "checkout-x", "ben");

        // Assert
        Assert.All(own.Take(5), answer => Assert.Equal(NotRecognized, answer));
        Assert.Equal(TooMany, own[^1]);
        Assert.Equal(NotRecognized, otherCustomer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AVisitorWithAnAddressOfTheirOwn_IsHeldToFive_WhateverCheckoutOrAccountTheyUse(bool overTheApi)
    {
        // Act
        var own = await TryManyAsync(5, i => TryAsync(overTheApi, PublicAddress, "checkout-" + i));
        var again = await TryAsync(overTheApi, PublicAddress, "checkout-x");
        var signedIn = await TryAsync(overTheApi, PublicAddress, "checkout-y", "ana");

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

    // Tries a code no card has and returns what the visitor is told.
    private async Task<string> TryAsync(bool overTheApi, string address, string checkoutId, string userName = null)
    {
        var httpContext = Create(address, userName);
        var cards = Mock.Of<IGiftCardStore>();

        // The invoice builder isn't reached by a code that isn't found.
        var giftCards = new GiftCardCheckoutService(
            cards,
            _limiter,
            (CheckoutInvoiceBuilder)RuntimeHelpers.GetUninitializedObject(typeof(CheckoutInvoiceBuilder)),
            new Clock(),
            _locks,
            RecipeRoundTrip.Localizer<GiftCardCheckoutService>());
        var session = new CheckoutSession
        {
            SessionId = checkoutId,
            Currency = "USD",
            CurrentStep = CheckoutConstants.PaymentStepKey,
            Steps = [new CheckoutFlowStep { Key = CheckoutConstants.PaymentStepKey }],
        };

        if (!overTheApi)
        {
            var context = PostedFormUpdateModel.CreateContext(new CheckoutGiftCardViewModel { GiftCardCode = "WRONG" });
            await new GiftCardCheckoutFlowDisplayDriver(cards, giftCards, new HttpContextAccessor { HttpContext = httpContext }).UpdateAsync(new CheckoutFlow(session), context);

            return context.Updater.ModelState.Values.SelectMany(entry => entry.Errors).Single().ErrorMessage;
        }

        var store = new Mock<ICheckoutSessionStore>();
        store.Setup(value => value.GetAsync(checkoutId, It.IsAny<CheckoutSessionStatus>(), It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var apply = typeof(OrderCheckoutApiEndpoints).GetMethod("ApplyGiftCardAsync", BindingFlags.NonPublic | BindingFlags.Static);
        var result = await (Task<Results<Ok<ApiCheckout>, ValidationProblem, ProblemHttpResult>>)apply.Invoke(null, [checkoutId, new ApiGiftCardRequest { Code = "WRONG" }, httpContext, store.Object, giftCards]);

        return Assert.IsType<ValidationProblem>(result.Result).ProblemDetails.Errors["code"].Single();
    }
}
