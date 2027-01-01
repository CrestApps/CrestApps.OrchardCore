using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Controllers;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// The pay-link page starts the checkout that pays its transaction, and passes itself as the place the customer
/// returns to, so they come back to it after paying or when they decide not to pay.
/// </summary>
public sealed class TransactionPayControllerTests
{
    private readonly IAttemptLimiter _limiter = Mock.Of<IAttemptLimiter>(limiter => limiter.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()) == Task.FromResult(AttemptLimitResult.Unlimited));

    [Fact]
    public async Task Pay_StartsTheCheckoutWithThePayLinkPageAsItsReturnUrl()
    {
        // Arrange
        StartCheckoutRequest started = null;

        var engine = new Mock<ICheckoutEngine>();
        engine
            .Setup(e => e.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .Callback<StartCheckoutRequest, CancellationToken>((request, _) => started = request)
            .ReturnsAsync(new CheckoutSession { SessionId = "session-1", CurrentStep = CheckoutConstants.PaymentStepKey });

        var controller = CreateController(engine.Object);

        // Act
        var result = await controller.Pay("token-1", _limiter);

        // Assert
        var redirect = Assert.IsType<RedirectToRouteResult>(result);

        Assert.Equal(CheckoutConstants.RouteNames.Step, redirect.RouteName);
        Assert.NotNull(started);
        Assert.Equal(TransactionsConstants.ReferenceTypes.Transaction, started.ReferenceType);
        Assert.Equal("transaction-1", started.ReferenceId);
        Assert.Equal("/transactions/pay/token-1", started.ReturnUrl);
        Assert.True(CheckoutReturnInfo.IsLocalUrl(started.ReturnUrl));
        Assert.False(string.IsNullOrEmpty(started.ReturnText));
        Assert.False(string.IsNullOrEmpty(started.Title));
    }

    [Fact]
    public async Task Pay_WhileAPaymentIsBeingProcessed_GoesBackToThePayLinkPage_WithoutACheckout()
    {
        // Arrange
        var engine = new Mock<ICheckoutEngine>();
        var controller = CreateController(engine.Object, new PaymentAttempt { ItemId = "attempt-1" });

        // Act
        var result = await controller.Pay("token-1", _limiter);

        // Assert
        Assert.Equal(TransactionsConstants.RouteNames.Pay, Assert.IsType<RedirectToRouteResult>(result).RouteName);
        engine.Verify(e => e.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// #1801: over the limit on checkouts started, the payer read a JSON text in place of the page, and the amount they
    /// typed was gone.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(20)]
    public async Task Pay_OverTheLimit_ShowsThePageWithTheAmount_WithoutACheckout(int? amount)
    {
        // Arrange
        var engine = new Mock<ICheckoutEngine>();
        var controller = CreateController(engine.Object, isPartialPaymentAllowed: true);
        controller.HttpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("203.0.113.7");

        // Act
        var result = await controller.Pay("token-1", RefusedAttempts.CreateLimiter(), amount);

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        var page = Assert.IsAssignableFrom<TransactionPayViewModel>(view.Model);

        RefusedAttempts.AssertRefused(controller.HttpContext);
        Assert.Equal(nameof(TransactionPayController.Index), view.ViewName);
        Assert.Equal("transaction-1", page.Transaction.ItemId);
        Assert.Equal("token-1", page.Token);
        Assert.True(page.CanPay);
        Assert.Equal(RefusedAttempts.Minutes, page.MinutesToWait);
        Assert.Equal((decimal?)amount, page.Amount);
        engine.Verify(e => e.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A link that names no transaction shows nothing about one, whether or not the limit is reached.
    /// </summary>
    [Fact]
    public async Task Pay_WithAnAlteredLink_OverTheLimit_ShowsThatTheLinkIsInvalid()
    {
        // Arrange
        var controller = CreateController(Mock.Of<ICheckoutEngine>());

        // Act
        var result = await controller.Pay("altered", RefusedAttempts.CreateLimiter());

        // Assert
        Assert.Equal("Invalid", Assert.IsType<ViewResult>(result).ViewName);
        Assert.Equal(StatusCodes.Status200OK, controller.HttpContext.Response.StatusCode);
    }

    private static TransactionPayController CreateController(ICheckoutEngine engine, PaymentAttempt inFlight = null, bool isPartialPaymentAllowed = false)
    {
        var payLinks = new Mock<ITransactionPayLinkService>();
        payLinks.Setup(service => service.GetTransactionId("token-1")).Returns("transaction-1");

        var store = new FakeTransactionStore(new Transaction
        {
            ItemId = "transaction-1",
            Title = "Registration fee",
            Currency = "USD",
            Amount = 50m,
            TotalAmount = 50m,
            Status = TransactionStatus.Outstanding,
            AllowPartialPayment = isPartialPaymentAllowed,
        });

        var services = new ServiceCollection();
        services.AddSingleton(engine);
        services.AddSingleton(Mock.Of<IPaymentsInFlight>(payments => payments.FindAsync("transaction-1", It.IsAny<CancellationToken>()) == Task.FromResult(inFlight)));

        var urlHelper = new Mock<IUrlHelper>();
        urlHelper
            .Setup(helper => helper.RouteUrl(It.Is<UrlRouteContext>(context => context.RouteName == TransactionsConstants.RouteNames.Pay)))
            .Returns("/transactions/pay/token-1");

        return new TransactionPayController(
            payLinks.Object,
            TransactionManagerFactory.Create(store),
            new ModelShapeFactory(),
            new PassThroughStringLocalizer<TransactionPayController>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                },
            },
            Url = urlHelper.Object,
            TempData = Mock.Of<ITempDataDictionary>(),
        };
    }
}
