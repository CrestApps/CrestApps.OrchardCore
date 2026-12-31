using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Staff change a draft while its buyer has a checkout of it open. The checkout is closed first, in whichever currency it is, and the
/// draft stays as it is when that can't be done.
/// </summary>
public sealed class OrderOpenCheckoutsTests
{
    private readonly OrderCurrencyFixture _fixture = new();
    private readonly Mock<ICheckoutEngine> _engine = new();

    [Theory]
    [InlineData("USD", CheckoutCompletionStatus.Canceled, true)]
    [InlineData("eur", CheckoutCompletionStatus.Canceled, true)]
    [InlineData("USD", CheckoutCompletionStatus.Pending, false)]
    [InlineData("eur", CheckoutCompletionStatus.AlreadyCompleted, false)]
    public async Task AnOpenCheckout_IsClosed_BeforeTheDraftChanges(string billed, CheckoutCompletionStatus status, bool isClosed)
    {
        // Arrange
        var checkouts = Create(billed, status);

        // Act
        var closed = await checkouts.CloseAllAsync(NewDraft(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((isClosed, isClosed), closed);
        _engine.Verify(engine => engine.CloseUnpaidAsync("checkout-1", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ADraftNobodyHasOpen_CanBeChanged()
    {
        // Arrange
        var checkouts = Create(billed: null, CheckoutCompletionStatus.NotFound);

        // Act
        var closed = await checkouts.CloseAllAsync(NewDraft(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((true, false), closed);
    }

    /// <summary>
    /// The pay link closes only what can't be paid any more.
    /// </summary>
    [Theory]
    [InlineData("USD", 1)]
    [InlineData("eur", 0)]
    public async Task ThePayLink_ClosesACheckoutInAnotherCurrency(string billed, int closed)
    {
        // Arrange
        var checkouts = Create(billed, CheckoutCompletionStatus.Canceled);

        // Act
        await checkouts.CloseInOtherCurrenciesAsync(NewDraft(), TestContext.Current.CancellationToken);

        // Assert
        _engine.Verify(engine => engine.CloseUnpaidAsync("checkout-1", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(closed));
    }

    private static Order NewDraft()
    {
        var draft = OrderCurrencyFixture.NewOrder();
        draft.Currency = "EUR";

        return draft;
    }

    private OrderOpenCheckouts Create(string billed, CheckoutCompletionStatus status)
    {
        if (billed is not null)
        {
            _fixture.AddCheckout(billed);
        }

        _engine
            .Setup(engine => engine.CloseUnpaidAsync("checkout-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = status });

        var payments = new OrderPayments(_fixture.Payments, Mock.Of<IPaymentRefundStore>(), Mock.Of<ICheckoutPaymentProviderResolver>(), _fixture.Checkouts);

        return new OrderOpenCheckouts(payments, _fixture.Checkouts, new ServiceCollection().AddSingleton(_engine.Object).BuildServiceProvider());
    }
}
