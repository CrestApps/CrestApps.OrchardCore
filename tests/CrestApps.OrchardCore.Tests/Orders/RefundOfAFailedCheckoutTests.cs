using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// A checkout of an order fails after one of its two payments was taken, so that payment is given back, and the store cancels
/// the order later. The payment is put in front of staff once when the money didn't go back: when its refund is turned down
/// (issue 1798), or when the checkout is canceled (issue 1794), and never by both.
/// </summary>
public sealed class RefundOfAFailedCheckoutTests
{
    private static readonly DateTime _now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private readonly TestClock _clock = new(_now);
    private readonly InMemoryPaymentRefundStore _refunds = new();
    private readonly List<PaymentIssue> _issues = [];

    [Theory]
    [InlineData(RefundStatus.Failed)]
    [InlineData(RefundStatus.Canceled)]
    public async Task ARefundTurnedDownAtOnce_IsListedOnce(RefundStatus answer)
    {
        // Arrange
        var engine = await CreateEngineAsync(answer);

        // Act
        await engine.TryCompleteAsync("page-1", TestContext.Current.CancellationToken);
        _clock.UtcNow = _now.AddHours(1);
        var canceled = await engine.CancelAsync("page-1", "The store canceled the order.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(CheckoutCompletionStatus.Canceled, canceled.Status);
        var issue = Assert.Single(_issues);
        Assert.Equal((PaymentIssueKinds.RefundFailed, "pi_1", 40m), (issue.Kind, issue.ProviderReference, issue.Amount));
    }

    [Theory]
    [InlineData(RefundStatus.Failed)]
    [InlineData(RefundStatus.Canceled)]
    public async Task ARefundTurnedDownLater_IsListedOnce_WhenTheCheckoutIsCanceled(RefundStatus answer)
    {
        // Arrange: the provider takes the refund on, and says days later that it couldn't make it.
        var engine = await CreateEngineAsync(RefundStatus.Pending);

        // Act
        await engine.TryCompleteAsync("page-1", TestContext.Current.CancellationToken);
        Assert.Empty(_issues);

        _clock.UtcNow = _now.AddDays(2);
        var refund = Assert.Single(await _refunds.GetAllAsync(TestContext.Current.CancellationToken));
        refund.Status = answer;
        refund.CompletedUtc = _clock.UtcNow;

        _clock.UtcNow = _now.AddDays(3);
        await engine.CancelAsync("page-1", "The store canceled the order.", TestContext.Current.CancellationToken);

        // Assert
        var issue = Assert.Single(_issues);
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, "pi_1", 40m), (issue.Kind, issue.ProviderReference, issue.Amount));
    }

    /// <summary>
    /// A payment whose refund was turned down without anybody being told, by an earlier version or because the issue couldn't be
    /// saved, is still money the store holds: canceling the checkout lists it.
    /// </summary>
    [Fact]
    public async Task ARefundTurnedDownThatNobodyWasToldOf_IsListed_WhenTheCheckoutIsCanceled()
    {
        // Arrange
        var engine = await CreateEngineAsync(RefundStatus.Failed, savesTheFirstIssue: false);

        // Act
        await engine.TryCompleteAsync("page-1", TestContext.Current.CancellationToken);
        _issues.Clear();
        _clock.UtcNow = _now.AddHours(1);
        await engine.CancelAsync("page-1", "The store canceled the order.", TestContext.Current.CancellationToken);

        // Assert
        var issue = Assert.Single(_issues);
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, "pi_1", 40m), (issue.Kind, issue.ProviderReference, issue.Amount));
    }

    // The engine with the order's own handler, for a checkout whose first payment was taken and whose second is declined.
    private async Task<DefaultCheckoutEngine> CreateEngineAsync(RefundStatus refundAnswer, bool savesTheFirstIssue = true)
    {
        var sessions = new InMemoryCheckoutSessionStore();
        var session = new CheckoutSession { SessionId = "page-1", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1", Status = CheckoutSessionStatus.PaymentPending, Currency = "USD" };
        session.Put(new CheckoutInvoice { Currency = "USD", InitialPaymentAmount = 40m, FirstRecurringPaymentAmount = 5m, DueNow = 45m, GrandTotal = 45m });
        sessions.Seed(session);

        var attempts = new InMemoryPaymentAttemptStore();
        await attempts.CreateAsync(new PaymentAttempt { ItemId = "attempt-1", SessionId = "page-1", ObligationId = CheckoutObligations.OneTime, ProviderKey = "card", State = PaymentAttemptState.Succeeded, TransactionId = "pi_1", ConfirmedAmount = 40m, Currency = "USD" }, TestContext.Current.CancellationToken);

        var reconciliation = new Mock<ICheckoutReconciliationService>();
        reconciliation
            .Setup(service => service.ReconcileAsync(It.IsAny<CheckoutSession>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutReconciliationResult { HasAttempts = true, SettledObligationIds = { CheckoutObligations.OneTime }, FailedObligationIds = { "plan" } });

        var refundService = new Mock<ICheckoutRefundService>();
        refundService
            .Setup(service => service.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
            .Returns(async (RequestPaymentRefundContext context, CancellationToken cancellationToken) =>
            {
                var refund = new PaymentRefund
                {
                    SessionId = context.SessionId,
                    OriginalTransactionId = context.OriginalTransactionId,
                    OriginalAttemptId = "attempt-1",
                    RefundGrossAmount = 40m,
                    Currency = "USD",
                    Status = refundAnswer,
                    CompletedUtc = refundAnswer == RefundStatus.Pending ? null : _clock.UtcNow,
                };

                await _refunds.CreateAsync(refund, cancellationToken);

                return refund;
            });

        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentIssue, CancellationToken>((issue, _) => _issues.Add(issue))
            .ReturnsAsync((PaymentIssue issue, CancellationToken _) => savesTheFirstIssue || issue.Kind != PaymentIssueKinds.RefundFailed);

        var orders = new Mock<IOrderStore>();
        orders
            .Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Canceled, CheckoutSessionId = "page-1", Currency = "USD" });

        var providers = Mock.Of<ICheckoutPaymentProviderResolver>(resolver => resolver.GetProvider("card") == Mock.Of<ICheckoutPaymentProvider>());
        var handler = new OrderCheckoutHandler(
            orders.Object,
            Mock.Of<IOrderService>(),
            [],
            Mock.Of<ICartStore>(),
            providers,
            _clock,
            NullLogger<OrderCheckoutHandler>.Instance,
            new PassThroughStringLocalizer<OrderCheckoutHandler>(),
            attempts,
            recorder.Object,
            _refunds);

        return new DefaultCheckoutEngine(
            sessions,
            attempts,
            providers,
            Mock.Of<ICheckoutRecurringPaymentProviderResolver>(),
            reconciliation.Object,
            refundService.Object,
            [handler],
            new global::OrchardCore.Locking.LocalLock(NullLogger<global::OrchardCore.Locking.LocalLock>.Instance),
            Mock.Of<ISession>(),
            _clock,
            NullLogger<DefaultCheckoutEngine>.Instance,
            paymentRecorders: new CheckoutPaymentRecorders(recorder.Object));
    }
}
