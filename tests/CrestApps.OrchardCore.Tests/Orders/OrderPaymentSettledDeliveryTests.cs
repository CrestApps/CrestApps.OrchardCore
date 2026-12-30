using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// An order paid later is settled once: a delivery that fails then is never tried again by itself, so the others still
/// run and staff are told, or, for an installment plan, the whole completion is tried again.
/// </summary>
public sealed class OrderPaymentSettledDeliveryTests
{
    private readonly Order _order = new() { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD" };
    private readonly Mock<IOrderEventHandler> _failing = new();
    private readonly Mock<IOrderEventHandler> _working = new();
    private readonly List<PaymentIssue> _issues = [];

    public OrderPaymentSettledDeliveryTests()
    {
        _failing.Setup(handler => handler.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The file store is down."));
    }

    [Fact]
    public async Task ADeliveryThatFails_DoesNotStopTheOthers_AndStaffAreToldOnce()
    {
        // Arrange
        var handler = CreateHandler();
        var transaction = new Transaction { ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1" };

        // Act
        await handler.StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);
        await handler.StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(_order.IsPaymentCollected);
        _working.Verify(value => value.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()), Times.Once);

        var issue = Assert.Single(_issues);

        Assert.Equal(PaymentIssueKinds.OrderNotDelivered, issue.Kind);
        Assert.Equal("order-1", issue.ReferenceId);
        Assert.Contains("1001", issue.Message, StringComparison.Ordinal);
        Assert.Contains("The file store is down.", issue.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeliveryThatFails_AfterAnInstallmentPlanPaidTheOrder_FailsTheCompletion_SoItIsTriedAgain()
    {
        // Arrange
        var handler = CreateHandler();
        var plan = new InstallmentPlan
        {
            ItemId = "plan-1",
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
            Payments = [new InstallmentPlanPayment { Number = 1, Status = InstallmentPaymentStatus.Paid }],
        };
        var context = new InstallmentPlanCompletedContext(plan);

        // Act
        var exception = await Assert.ThrowsAsync<AggregateException>(() => handler.CompletedAsync(context, TestContext.Current.CancellationToken));

        // Assert
        Assert.IsType<InvalidOperationException>(Assert.Single(exception.InnerExceptions));
        _working.Verify(value => value.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Empty(_issues);
    }

    [Fact]
    public async Task ADeliveryThatTimesOut_CountsAsFailed()
    {
        // Arrange: an HTTP client that times out throws a canceled task, though nobody canceled the request.
        _failing.Setup(value => value.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TaskCanceledException("The request timed out."));
        var handler = CreateHandler();
        var transaction = new Transaction { ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1" };

        // Act
        await handler.StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        _working.Verify(value => value.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(PaymentIssueKinds.OrderNotDelivered, Assert.Single(_issues).Kind);
    }

    private OrderPaymentSettledTransactionHandler CreateHandler()
    {
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(_order);

        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder.Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => _issues.Add(issue))
            .ReturnsAsync(true);

        return new OrderPaymentSettledTransactionHandler(
            orders.Object,
            Mock.Of<ITransactionStore>(),
            [_failing.Object, _working.Object],
            Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc)),
            NullLogger<OrderPaymentSettledTransactionHandler>.Instance,
            new PassThroughStringLocalizer<OrderPaymentSettledTransactionHandler>(),
            recorder.Object);
    }
}
