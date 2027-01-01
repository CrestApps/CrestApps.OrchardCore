using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Handlers;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// A payment that was at its provider when the store was updated completes its order, which gets the payment's currency then.
/// </summary>
public sealed class OrderCurrencyEventHandlerTests
{
    private readonly OrderCurrencyFixture _fixture = new();
    private readonly Mock<IOrderStore> _orders = new();

    /// <summary>
    /// An order is in the currency it was paid in, also when staff moved it to another while its buyer had a card form open.
    /// </summary>
    [Theory]
    [InlineData(null, "USD", "USD", 1)]
    [InlineData("usd", "USD", "usd", 0)]
    [InlineData("EUR", "USD", "USD", 1)]
    [InlineData("EUR", null, "EUR", 0)]
    public async Task APaidOrder_IsInTheCurrencyOfItsPayment(string currency, string payment, string expected, int updates)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        order.Currency = currency;
        await _fixture.AddPaymentAsync(payment);

        // Act
        await PayAsync(order);

        // Assert
        Assert.Equal(expected, order.Currency);
        Assert.Equal(updates, _fixture.Timeline.Entries.Count);
        Assert.Equal(updates, _fixture.Issues.Count(issue => issue.Kind == PaymentIssueKinds.OrderChargedInAnotherCurrency));
        _orders.Verify(store => store.UpdateAsync(order, It.IsAny<CancellationToken>()), Times.Exactly(updates));
    }

    /// <summary>
    /// The money arrived, so nothing that goes wrong with the currency undoes the payment, and a product that can't be read
    /// doesn't keep the order from getting the payment's.
    /// </summary>
    [Theory]
    [InlineData("USD", "USD", 1)]
    [InlineData(null, null, 0)]
    public async Task APayment_IsKept_WhenAProductCannotBeRead(string payment, string expected, int updates)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        await _fixture.AddPaymentAsync(payment);
        _fixture.ContentManager.Setup(manager => manager.GetVersionAsync("blanket-v1")).ThrowsAsync(new InvalidOperationException("The product can't be read."));

        // Act
        await PayAsync(order);

        // Assert
        Assert.Equal((OrderStatus.Paid, expected), (order.Status, order.Currency));
        Assert.Equal(updates, _fixture.Timeline.Entries.Count);
        _orders.Verify(store => store.UpdateAsync(order, It.IsAny<CancellationToken>()), Times.Exactly(updates));
    }

    /// <summary>
    /// A payment that an earlier, canceled checkout took is listed for a refund. The order is in the currency of the checkout that
    /// paid it, also when that one came to zero and has no payment.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("EUR")]
    public async Task APaymentOfAnotherCheckout_DoesNotSetTheOrdersCurrency(string paidIn)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        order.Currency = "EUR";
        await _fixture.AddPaymentAsync("USD", sessionId: "checkout-0");

        if (paidIn is not null)
        {
            await _fixture.AddPaymentAsync(paidIn);
        }

        // Act
        await PayAsync(order);

        // Assert
        Assert.Equal("EUR", order.Currency);
        Assert.Empty(_fixture.Issues);
    }

    /// <summary>
    /// A save that fails discards everything else of the completion, so the checkout has to hear of it and run it again.
    /// </summary>
    [Fact]
    public async Task AFailedSave_IsNotHidden()
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.Paid);
        await _fixture.AddPaymentAsync("USD");
        _orders.Setup(store => store.UpdateAsync(order, It.IsAny<CancellationToken>())).Throws(new ConcurrencyException(new Document()));

        // Act and assert
        await Assert.ThrowsAsync<ConcurrencyException>(() => PayAsync(order));
    }

    [Fact]
    public async Task TheReportOfAnOrder_ClosesWhenAPaymentUnderWayCompletesIt()
    {
        // Arrange: reported while its payment was at the provider.
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.AwaitingPayment, "changed");
        await _fixture.CreateIssues().ReportUnpayableAsync(order, isBeingPaid: true, TestContext.Current.CancellationToken);
        await _fixture.AddPaymentAsync("USD");
        order.Status = OrderStatus.Paid;
        order.PaidUtc = OrderCurrencyFixture.Now;

        // Act
        await PayAsync(order);

        // Assert
        Assert.Equal(PaymentIssueStatus.Resolved, Assert.Single(_fixture.Issues).Status);
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment, PaymentIssueStatus.Resolved)]
    [InlineData(OrderStatus.Paid, PaymentIssueStatus.Open)]
    public async Task TheReportOfAnOrder_ClosesWhenTheOrderIsCanceled_UnlessItWasPaid(OrderStatus before, PaymentIssueStatus expected)
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder(before, "changed");
        await (before == OrderStatus.Paid
            ? _fixture.CreateIssues().ReportPaymentsAsync(order, [], TestContext.Current.CancellationToken)
            : _fixture.CreateIssues().ReportUnpayableAsync(order, cancellationToken: TestContext.Current.CancellationToken));
        order.Status = OrderStatus.Canceled;

        // Act
        await CreateHandler().CanceledAsync(new OrderCanceledContext(order, OrderCancelReason.CanceledByStore), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, Assert.Single(_fixture.Issues).Status);
    }

    private Task PayAsync(Order order)
        => CreateHandler().PaidAsync(new OrderPaidContext(order), TestContext.Current.CancellationToken);

    private OrderCurrencyEventHandler CreateHandler()
        => new(new Lazy<OrderCurrencyService>(_fixture.Create), _fixture.CreateIssues(), _orders.Object, NullLogger<OrderCurrencyEventHandler>.Instance);
}
