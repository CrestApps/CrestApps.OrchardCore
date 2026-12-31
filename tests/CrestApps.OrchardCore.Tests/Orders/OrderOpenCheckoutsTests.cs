using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Staff change a draft while its buyer has a checkout of it open. The checkout is closed first, in whichever currency it is, and the
/// draft stays as it is when that can't be done or when it changed meanwhile.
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
        var stored = OrderCurrencyFixture.NewOrder();
        var checkouts = Create(billed, status, stored);

        // Act
        var (order, hasClosed) = await checkouts.PrepareChangeAsync(NewDraft(), TestContext.Current.CancellationToken);

        // Assert: closing commits, so the order to go on with is the stored one.
        Assert.Equal((isClosed ? stored : null, isClosed), (order, hasClosed));
        _engine.Verify(engine => engine.CloseUnpaidAsync("checkout-1", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ADraftNobodyHasOpen_IsChangedAsItWasRead()
    {
        // Arrange
        var draft = NewDraft();
        var checkouts = Create(billed: null, CheckoutCompletionStatus.NotFound, OrderCurrencyFixture.NewOrder());

        // Act
        var (order, hasClosed) = await checkouts.PrepareChangeAsync(draft, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(draft, order);
        Assert.False(hasClosed);
        _fixture.Orders.Verify(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment, 0)]
    [InlineData(OrderStatus.Draft, 5)]
    public async Task ADraftThatChangedWhileACheckoutWasClosed_IsNotOverwritten(OrderStatus storedAs, int changedAfterSeconds)
    {
        // Arrange
        var stored = OrderCurrencyFixture.NewOrder(storedAs);
        stored.ModifiedUtc = stored.ModifiedUtc.AddSeconds(changedAfterSeconds);
        var checkouts = Create("EUR", CheckoutCompletionStatus.Canceled, stored);

        // Act and assert: whoever saves the draft tells staff to try again.
        await Assert.ThrowsAsync<ConcurrencyException>(() => checkouts.PrepareChangeAsync(NewDraft(), TestContext.Current.CancellationToken));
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
        var checkouts = Create(billed, CheckoutCompletionStatus.Canceled, OrderCurrencyFixture.NewOrder());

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

    private OrderOpenCheckouts Create(string billed, CheckoutCompletionStatus status, Order stored)
    {
        if (billed is not null)
        {
            _fixture.AddCheckout(billed);
        }

        _fixture.Orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(stored);
        _engine
            .Setup(engine => engine.CloseUnpaidAsync("checkout-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = status });

        var payments = new OrderPayments(_fixture.Payments, Mock.Of<IPaymentRefundStore>(), Mock.Of<ICheckoutPaymentProviderResolver>(), _fixture.Checkouts);

        return new OrderOpenCheckouts(payments, _fixture.Checkouts, _engine.Object, _fixture.Orders.Object);
    }
}
