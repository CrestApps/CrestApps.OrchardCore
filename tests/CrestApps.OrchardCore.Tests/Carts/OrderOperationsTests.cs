using System.Text.Encodings.Web;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Tests.Customers;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Carts;

/// <summary>
/// What the store does to an order from its page: refunds that show on the order with who gave them, and cancels
/// that give the money back, cancel what Pay Later still has to collect, and can put the stock back.
/// </summary>
public sealed class OrderOperationsTests
{
    private static readonly DateTime _now = new(2026, 10, 18, 12, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryOrderStore _orders = new();
    private readonly InMemoryTimelineService _timeline = new();
    private readonly RecordingHandler _handler = new();
    private readonly FakeDistributedLock _locks = new();

    [Fact]
    public async Task ARefund_ShowsOnTheOrder_Once_AndOnlyAFullRefundPutsTheStockBack()
    {
        var order = PaidOrder();
        var service = OrderService();

        Assert.True(await service.RecordRefundAsync(order, Refund("r1", 50m), restock: true, TestContext.Current.CancellationToken));
        Assert.Equal(OrderRefundStatus.PartiallyRefunded, order.RefundStatus);
        Assert.False(_handler.Refunds[^1].Restock);

        // Reported again when it is reconciled: counted once.
        Assert.False(await service.RecordRefundAsync(order, Refund("r1", 50m), restock: true, TestContext.Current.CancellationToken));

        Assert.True(await service.RecordRefundAsync(order, Refund("r2", 186.50m), restock: true, TestContext.Current.CancellationToken));
        Assert.Equal(OrderRefundStatus.Refunded, order.RefundStatus);
        Assert.Equal(236.50m, order.RefundedAmount);
        Assert.True(_handler.Refunds[^1].Restock);
        Assert.Equal(2, _handler.Refunds.Count);
    }

    [Fact]
    public async Task OnlyTheStore_CancelsAPaidOrder()
    {
        var order = PaidOrder();
        var service = OrderService();

        Assert.False(await service.CancelAsync(order, OrderCancelReason.CheckoutCanceled, TestContext.Current.CancellationToken));
        Assert.Equal(OrderStatus.Paid, order.Status);

        Assert.True(await service.CancelAsync(order, OrderCancelReason.CanceledByStore, restock: true, TestContext.Current.CancellationToken));
        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.True(Assert.Single(_handler.Cancels).Restock);
    }

    [Fact]
    public async Task RefundingFromTheOrder_RefundsItsPayment_UpToWhatIsLeft()
    {
        var order = PaidOrder();
        var refunds = new List<RequestPaymentRefundContext>();
        var services = CardPaymentServices(refunds);
        var operations = Operations(services);

        var tooMuch = await operations.RefundAsync(order, 300m, "Too much", restock: false, "admin", TestContext.Current.CancellationToken);
        Assert.False(tooMuch.Succeeded);
        Assert.Empty(refunds);

        var result = await operations.RefundAsync(order, 50m, "Scratched strap", restock: false, "admin", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(50m, result.Refunded);
        var refund = Assert.Single(refunds);
        Assert.Equal(50m, refund.Amount);
        Assert.Equal("pi_1", refund.OriginalTransactionId);
        Assert.Equal("Scratched strap", refund.Reason);
    }

    [Theory]
    [InlineData("the order's own payment")]
    [InlineData("a payment of what is still owed")]
    public async Task CancelingAnOrder_WithAPaymentOnItsWay_IsRefusedBeforeAnythingChanges(string onItsWay)
    {
        // Arrange
        var order = PaidOrder();
        var pending = new PaymentAttempt { ItemId = "a2", SessionId = "session-1", State = PaymentAttemptState.Pending, IsOffSession = true, ProviderKey = "test", Currency = "USD" };
        var commands = new Mock<ITransactionCommandService>(MockBehavior.Strict);
        var transactions = new Mock<ITransactionStore>();
        transactions
            .Setup(value => value.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<TransactionQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PageResult<Transaction>
            {
                Count = 1,
                Entries = [new Transaction { ItemId = "tx-1", Status = TransactionStatus.Outstanding, TotalAmount = 100m, Amount = 100m, Currency = "USD" }],
            });

        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(value => value.GetBySessionAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(onItsWay == "the order's own payment" ? [pending] : []);

        var inFlight = new Mock<IPaymentsInFlight>();
        inFlight
            .Setup(value => value.FindAsync("tx-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(onItsWay == "the order's own payment" ? null : pending);

        var refundService = new Mock<ICheckoutRefundService>(MockBehavior.Strict);
        var services = new ServiceCollection()
            .AddSingleton(commands.Object)
            .AddSingleton(transactions.Object)
            .AddSingleton(attempts.Object)
            .AddSingleton(inFlight.Object)
            .AddSingleton(refundService.Object)
            .BuildServiceProvider();
        var status = order.Status;

        // Act
        var result = await Operations(services).CancelAsync(order, "Out of stock", refund: true, restock: true, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("still being processed", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Equal(status, order.Status);
        Assert.Empty(_handler.Cancels);
    }

    /// <summary>
    /// An order opened to pay on two devices has two checkouts and names the newest. Canceling looked at that one alone, so
    /// the older one could still take the money.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelingAnUnpaidOrder_LooksAtEveryCheckoutOfIt(bool olderIsBeingPaid)
    {
        // Arrange
        var order = PaidOrder();
        order.Status = OrderStatus.AwaitingPayment;
        order.CheckoutSessionId = "session-2";

        var sessions = new CrestApps.OrchardCore.Tests.Checkout.Fakes.InMemoryCheckoutSessionStore();

        foreach (var (id, status) in new[] { ("session-0", CheckoutSessionStatus.Expired), ("session-1", CheckoutSessionStatus.PaymentPending), ("session-2", CheckoutSessionStatus.Pending) })
        {
            sessions.Seed(new CheckoutSession { SessionId = id, ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1", Status = status, Currency = "USD" });
        }

        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(value => value.GetBySessionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => olderIsBeingPaid && id == "session-1"
                ? [new PaymentAttempt { ItemId = "a1", SessionId = id, State = PaymentAttemptState.Pending, IsOffSession = true, ProviderKey = "test", Currency = "USD" }]
                : []);

        var canceled = new List<string>();
        var engine = new Mock<ICheckoutEngine>();
        engine
            .Setup(value => value.CancelAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string id, string _, CancellationToken _) => canceled.Add(id))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled });

        var services = new ServiceCollection()
            .AddSingleton<ICheckoutSessionStore>(sessions)
            .AddSingleton(attempts.Object)
            .AddSingleton(engine.Object)
            .BuildServiceProvider();

        // Act
        var result = await Operations(services).CancelAsync(order, "Out of stock", refund: false, restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(!olderIsBeingPaid, result.Succeeded);
        Assert.Equal(olderIsBeingPaid ? OrderStatus.AwaitingPayment : OrderStatus.Canceled, order.Status);
        Assert.Equal(olderIsBeingPaid ? [] : ["session-1", "session-2"], canceled);
    }

    /// <summary>
    /// Issue 1794: a payment of an older checkout succeeded, and the checkout never finished, such as when the server
    /// stopped in between. Canceling the order canceled that checkout too, where nothing looks for money any more, and
    /// nothing said the payment had to be given back.
    /// </summary>
    [Theory]
    [InlineData(OrderStatus.AwaitingPayment)]
    [InlineData(OrderStatus.Paid)]
    public async Task CancelingAnOrder_WithAPaymentThatSucceededOnAnOlderCheckout_RecordsItForARefund(OrderStatus status)
    {
        // Arrange
        var order = PaidOrder();
        order.Status = status;
        order.CheckoutSessionId = "session-2";

        var payments = new CheckoutPayments(_orders, OrderService(), Clock(), _locks);
        payments.Sessions.Seed(OrderCheckout("session-1", CheckoutSessionStatus.PaymentPending));
        payments.Sessions.Seed(OrderCheckout("session-2", status == OrderStatus.Paid ? CheckoutSessionStatus.Completed : CheckoutSessionStatus.Pending));
        await payments.Attempts.CreateAsync(SucceededPayment("session-1", "pi_old", 40m, 3.20m), TestContext.Current.CancellationToken);

        // Act
        var result = await Operations(payments.Services).CancelAsync(order, "Out of stock", refund: false, restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(CheckoutSessionStatus.Canceled, (await payments.Sessions.GetAsync("session-1", TestContext.Current.CancellationToken)).Status);

        var issue = Assert.Single(payments.Issues);
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, "session-1", "pi_old", 43.20m, "USD"), (issue.Kind, issue.ReferenceId, issue.ProviderReference, issue.Amount, issue.Currency));
        Assert.Contains("261018-ABC123 had been canceled", issue.Message, StringComparison.Ordinal);
        Assert.Empty(payments.RefundRequests);
    }

    /// <summary>
    /// A checkout that can't be canceled, such as when the money it took can't be recorded, doesn't stop the others from being
    /// let go or undo the order's cancellation, and whoever canceled the order is told.
    /// </summary>
    [Fact]
    public async Task CancelingAnOrder_WhenOneCheckoutFails_LetsTheOthersGo_AndSaysSo()
    {
        // Arrange
        var order = PaidOrder();
        order.Status = OrderStatus.AwaitingPayment;
        order.CheckoutSessionId = "session-2";

        var sessions = new CrestApps.OrchardCore.Tests.Checkout.Fakes.InMemoryCheckoutSessionStore();
        sessions.Seed(OrderCheckout("session-1", CheckoutSessionStatus.PaymentPending));
        sessions.Seed(OrderCheckout("session-2", CheckoutSessionStatus.Pending));

        using var leaves = new CancellationTokenSource();
        var engine = new Mock<ICheckoutEngine>();
        // Its provider timed out, which isn't the caller giving up; and the caller leaves meanwhile.
        engine
            .Setup(value => value.CancelAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(leaves.Cancel)
            .ThrowsAsync(new TaskCanceledException("The provider didn't answer in time."));
        engine
            .Setup(value => value.CancelAsync("session-2", It.IsAny<string>(), It.Is<CancellationToken>(token => !token.IsCancellationRequested)))
            .ReturnsAsync(new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled });

        var services = new ServiceCollection()
            .AddSingleton<ICheckoutSessionStore>(sessions)
            .AddSingleton(engine.Object)
            .BuildServiceProvider();

        // Act
        var result = await Operations(services).CancelAsync(order, "Out of stock", refund: false, restock: false, "admin", leaves.Token);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.Contains("look for it under Payments", Assert.Single(result.Messages), StringComparison.Ordinal);
        engine.Verify(value => value.CancelAsync("session-2", It.IsAny<string>(), CancellationToken.None), Times.Once);
        Assert.Contains(_timeline.Entries, entry => entry.Body.Contains("Canceled the order", StringComparison.Ordinal));
    }

    /// <summary>
    /// The order's own checkout took the money without completing. Its payment is on the order's page, so the store chooses
    /// whether to refund it: refunded, nothing is left to record, and kept, it is recorded.
    /// </summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task CancelingAnUnpaidOrder_WhoseOwnCheckoutTookTheMoney_RecordsOnlyWhatWasNotRefunded(bool refund, int expectedIssues)
    {
        // Arrange
        var order = PaidOrder();
        order.Status = OrderStatus.AwaitingPayment;

        var payments = new CheckoutPayments(_orders, OrderService(), Clock(), _locks);
        payments.Sessions.Seed(OrderCheckout("session-1", CheckoutSessionStatus.PaymentPending));
        await payments.Attempts.CreateAsync(SucceededPayment("session-1", "pi_own", 40m), TestContext.Current.CancellationToken);

        // Act
        var result = await Operations(payments.Services).CancelAsync(order, "Out of stock", refund, restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(refund ? 40m : 0m, result.Refunded);
        Assert.Equal(refund ? 1 : 0, payments.RefundRequests.Count);
        Assert.Equal(expectedIssues, payments.Issues.Count);
        Assert.Equal(CheckoutSessionStatus.Canceled, (await payments.Sessions.GetAsync("session-1", TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task TwoRefundsOfTheSameOrderAtOnce_GiveTheCreditOnce()
    {
        // Arrange: a double submit of "refund as store credit".
        var order = PaidOrder();
        var started = new TaskCompletionSource();
        var finish = new TaskCompletionSource();
        var credited = 0;
        var refunder = new Mock<IOrderStoreCreditRefunder>();

        refunder.Setup(value => value.CanRefundAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        refunder.Setup(value => value.RefundAsync(It.IsAny<Order>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                if (Interlocked.Increment(ref credited) == 1)
                {
                    started.TrySetResult();
                    await finish.Task;
                }

                return true;
            });

        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(value => value.GetBySessionAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PaymentAttempt { ItemId = "a1", SessionId = "session-1", State = PaymentAttemptState.Succeeded, TransactionId = "pi_1", ProviderKey = "test", ConfirmedAmount = 215m, ConfirmedTaxAmount = 21.50m, Currency = "USD", CreatedUtc = _now }]);

        var refundStore = new Mock<IPaymentRefundStore>();
        refundStore.Setup(value => value.GetByOriginalTransactionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var services = new ServiceCollection()
            .AddSingleton(refunder.Object)
            .AddSingleton(NoTenders())
            .AddSingleton(attempts.Object)
            .AddSingleton(refundStore.Object)
            .BuildServiceProvider();
        var operations = Operations(services);

        // Act
        var first = operations.RefundAsync(order, 200m, "Damaged", restock: false, "admin", asStoreCredit: true, TestContext.Current.CancellationToken);

        await Task.WhenAny(started.Task, first);
        Assert.True(started.Task.IsCompleted, "The first refund didn't reach the store credit.");

        // The first still holds the order's refund lock, so the second waits for it, reads the order again and finds too
        // little left to give back.
        var second = operations.RefundAsync(order, 200m, "Damaged", restock: false, "admin", asStoreCredit: true, TestContext.Current.CancellationToken);

        Assert.False(second.IsCompleted);

        finish.SetResult();

        // Assert
        Assert.True((await first).Succeeded);
        Assert.False((await second).Succeeded);
        Assert.Equal(1, credited);
    }

    [Fact]
    public async Task ASplitRefund_GoesToTheCardFirst_AndTheRestToTheGiftCard()
    {
        // Arrange
        var order = SplitOrder();
        var payments = new SplitPayments();

        // Act
        var result = await Operations(payments.Build()).RefundAsync(order, 45m, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(45m, result.Refunded);
        Assert.Equal(("pi_new", 30m), Assert.Single(payments.Requested));
        Assert.Equal(15m, Assert.Single(payments.PutOnGiftCard));
        Assert.Equal(15m, Assert.Single(order.Refunds).Amount);
    }

    [Theory]
    [InlineData(RefundStatus.Pending)]
    [InlineData(RefundStatus.PendingManualReview)]
    public async Task ACardRefundStillToBeSettled_CountsAsRefunded_AndTheRestGoesToTheGiftCard(RefundStatus status)
    {
        // Arrange
        var payments = new SplitPayments { Answer = _ => status };

        // Act
        var result = await Operations(payments.Build()).RefundAsync(SplitOrder(), 45m, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(45m, result.Refunded);
        Assert.Single(result.Messages);
        Assert.Equal(15m, Assert.Single(payments.PutOnGiftCard));
    }

    [Theory]
    [InlineData(RefundStatus.Failed, 30)]
    [InlineData(RefundStatus.Failed, 50)]
    [InlineData(RefundStatus.Canceled, 30)]
    public async Task ADeclinedCardRefund_IsReported_AndNothingGoesToTheTransactionOrTheGiftCard(RefundStatus status, int amount)
    {
        // Arrange
        var order = SplitOrder();
        var payments = new SplitPayments { Answer = _ => status, TransactionPaid = 10m };

        // Act
        var result = await Operations(payments.Build()).RefundAsync(order, amount, "Damaged", restock: true, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("Card declined.", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Equal(0m, result.Refunded);
        Assert.Empty(payments.RefundedOnTransaction);
        Assert.Empty(payments.PutOnGiftCard);
        Assert.Empty(order.Refunds ?? []);
        Assert.Equal(OrderRefundStatus.None, order.RefundStatus);
    }

    [Fact]
    public async Task ARefusedCardRefund_IsReported_AndNothingGoesToTheGiftCard()
    {
        // Arrange
        var order = SplitOrder();
        var payments = new SplitPayments { Answer = _ => throw new InvalidOperationException("Locked.") };

        // Act
        var result = await Operations(payments.Build()).RefundAsync(order, 30m, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(result.Errors);
        Assert.Equal(0m, result.Refunded);
        Assert.Empty(payments.PutOnGiftCard);
        Assert.Empty(order.Refunds ?? []);
    }

    [Fact]
    public async Task AnEarlierCardRefundWaitingToBeSettledByHand_StopsTheRefund_AndThePlanSaysSo()
    {
        // Arrange: 10 of the newest card's 30 waits to be settled by hand, so 20 of it can still be refunded.
        var order = SplitOrder();
        var payments = new SplitPayments { OlderCardPaid = 25m };
        payments.Earlier.Add(new PaymentRefund { OriginalTransactionId = "pi_new", Status = RefundStatus.PendingManualReview, RefundGrossAmount = 10m });
        var operations = Operations(payments.Build());

        // Act
        var plan = await ((IOrderRefundPlanner)operations).PlanRefundAsync(order, 30m, asStoreCredit: false, TestContext.Current.CancellationToken);
        var result = await operations.RefundAsync(order, 30m, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("settled by hand", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Equal(0m, result.Refunded);
        Assert.Empty(payments.Requested);
        Assert.Empty(payments.PutOnGiftCard);
        Assert.Empty(order.Refunds ?? []);

        Assert.Empty(plan.Portions);
        Assert.Equal(20m, Assert.Single(plan.Skipped).Amount);
        Assert.Equal(30m, plan.NotCovered);
    }

    [Fact]
    public async Task ThePlan_KeepsWhatIsRefundedBeforeTheRefundStops()
    {
        // Arrange: the newest card can be refunded; an earlier refund of the older one waits to be settled by hand.
        var order = SplitOrder();
        var payments = new SplitPayments { OlderCardPaid = 25m };
        payments.Earlier.Add(new PaymentRefund { OriginalTransactionId = "pi_old", Status = RefundStatus.PendingManualReview, RefundGrossAmount = 5m });
        var operations = Operations(payments.Build());

        // Act
        var plan = await ((IOrderRefundPlanner)operations).PlanRefundAsync(order, 60m, asStoreCredit: false, TestContext.Current.CancellationToken);
        var result = await operations.RefundAsync(order, 60m, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(30m, result.Refunded);
        Assert.Collection(
            result.Errors,
            error => Assert.Contains("settled by hand", error, StringComparison.Ordinal),
            error => Assert.Equal("$30 was refunded before the refund stopped.", error));
        Assert.Empty(payments.PutOnGiftCard);

        Assert.Equal(30m, Assert.Single(plan.Portions).Amount);
        Assert.Equal(20m, Assert.Single(plan.Skipped).Amount);
        Assert.Equal(30m, plan.NotCovered);
    }

    [Theory]
    [InlineData("pi_old", 30, 2)]
    [InlineData("pi_new", 0, 1)]
    public async Task WhenOneOfTwoCardsFails_OnlyWhatWasRefundedBeforeItCounts(string failing, int refunded, int requests)
    {
        // Arrange
        var order = SplitOrder();
        var payments = new SplitPayments
        {
            OlderCardPaid = 25m,
            Answer = transactionId => transactionId == failing ? RefundStatus.Failed : RefundStatus.Succeeded,
        };

        // Act
        var result = await Operations(payments.Build()).RefundAsync(order, amount: null, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert: the errors also say what went back before the refund stopped, if anything did.
        string[] wentBack = refunded > 0 ? ["$30 was refunded before the refund stopped."] : [];

        Assert.Contains("Card declined.", result.Errors[0], StringComparison.Ordinal);
        Assert.Equal(wentBack, result.Errors.Skip(1));
        Assert.Equal(refunded, result.Refunded);
        Assert.Equal(requests, payments.Requested.Count);
        Assert.Empty(payments.PutOnGiftCard);
    }

    [Fact]
    public async Task AFailedTransactionRefund_StopsBeforeTheGiftCard_AndCountsWhatItGaveBack()
    {
        // Arrange: of the transaction's two payments, the first was refunded and the second declined.
        var order = SplitOrder();
        var answer = new TransactionCommandResult();
        answer.Refunds.Add(new PaymentRefund { Status = RefundStatus.Succeeded, RefundGrossAmount = 12m });
        answer.Refunds.Add(new PaymentRefund { Status = RefundStatus.Failed, RefundGrossAmount = 28m });
        answer.Fail("Card declined.");
        var payments = new SplitPayments { TransactionPaid = 40m, TransactionAnswer = answer };

        // Act
        var result = await Operations(payments.Build()).RefundAsync(order, amount: null, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Card declined.", "$42 was refunded before the refund stopped."], result.Errors);
        Assert.Equal(40m, Assert.Single(payments.RefundedOnTransaction));
        Assert.Equal(42m, result.Refunded);
        Assert.Empty(payments.PutOnGiftCard);
        Assert.Empty(order.Refunds ?? []);
    }

    [Fact]
    public async Task CancelingWithARefundThatFails_LeavesTheOrderAsItWas()
    {
        // Arrange
        var order = SplitOrder();
        var payments = new SplitPayments { Answer = _ => RefundStatus.Failed };

        // Act
        var result = await Operations(payments.Build()).CancelAsync(order, "Out of stock", refund: true, restock: true, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(0m, result.Refunded);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Null(order.CancelNote);
        Assert.Empty(_handler.Cancels);
        Assert.Empty(payments.PutOnGiftCard);
        Assert.Empty(order.Refunds ?? []);
    }

    [Theory]
    [InlineData("pi_old", 30)]
    [InlineData("pi_new", 0)]
    public async Task AReturnsRefundThatStopsPartWay_KeepsTheReturnOpen_AndTheRecordOfWhatWentBack(string failing, int refunded)
    {
        // Arrange
        SplitOrder();
        var payments = new SplitPayments
        {
            OlderCardPaid = 25m,
            Answer = transactionId => transactionId == failing ? RefundStatus.Failed : RefundStatus.Succeeded,
        };
        var store = new Mock<IOrderReturnStore>();
        var session = new Mock<ISession>();
        var orderReturn = new OrderReturn { ItemId = "return-1", OrderId = "order-1", Number = "RMA-1", Status = OrderReturnStatus.Approved };
        var returns = Returns(payments, store.Object, session.Object);

        // Act
        var problems = await returns.RefundAsync(orderReturn, 50m, "admin", TestContext.Current.CancellationToken);

        // Assert: a declined refund is kept too, or it would leave no trace on the 'Refunds' page.
        Assert.Contains("Card declined.", problems[0], StringComparison.Ordinal);
        Assert.Equal(refunded > 0 ? 2 : 1, problems.Count);
        Assert.Equal(OrderReturnStatus.Approved, orderReturn.Status);
        Assert.Equal(refunded, orderReturn.RefundedAmount);
        store.Verify(value => value.UpdateAsync(orderReturn, It.IsAny<CancellationToken>()), refunded > 0 ? Times.Once() : Times.Never());
        session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce());
    }

    [Fact]
    public async Task CancelingAPayLaterOrder_CancelsWhatIsStillOwed_AndSaysWhoDidIt()
    {
        var order = PaidOrder();
        var commands = new Mock<ITransactionCommandService>();
        commands.Setup(value => value.CancelAsync("tx-1", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new TransactionCommandResult());

        var transactions = new Mock<ITransactionStore>();
        transactions
            .Setup(value => value.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<TransactionQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PageResult<Transaction>
            {
                Count = 1,
                Entries = [new Transaction { ItemId = "tx-1", Status = TransactionStatus.Outstanding, TotalAmount = 236.50m, Amount = 236.50m, Currency = "USD" }],
            });

        var services = new ServiceCollection()
            .AddSingleton(commands.Object)
            .AddSingleton(transactions.Object)
            .BuildServiceProvider();

        var money = await Operations(services).GetMoneyAsync(order, TestContext.Current.CancellationToken);
        Assert.Equal(236.50m, money.Outstanding);
        Assert.Equal(0m, money.Refundable);

        var result = await Operations(services).CancelAsync(order, "Out of stock", refund: true, restock: true, "admin", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.Equal(OrderCancelReason.CanceledByStore, order.CancelReason);
        Assert.Equal("Out of stock", order.CancelNote);
        commands.Verify(value => value.CancelAsync("tx-1", "Out of stock", It.IsAny<CancellationToken>()), Times.Once);

        var note = Assert.Single(_timeline.Of(new RecordRef(OrderConstants.RecordKind, order.ItemId)));
        Assert.Equal("admin", note.AuthorName);
        Assert.Contains("Out of stock", note.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefundStartedAnywhere_IsRecordedOnItsOrder_WithWhoGaveIt()
    {
        var order = PaidOrder();
        var scope = new OrderOperationScope { ActorName = "admin" };

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions
            .Setup(value => value.GetManyAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CheckoutSession { SessionId = "session-1", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId }]);

        var recorder = new OrderRefundRecorder(
            _orders,
            OrderService(),
            scope,
            new ServiceCollection().BuildServiceProvider(),
            Clock(),
            new PassThroughLocalizer<OrderRefundRecorder>(),
            sessions.Object);

        var refund = new PaymentRefund { ItemId = "refund-1", SessionId = "session-1", RefundGrossAmount = 50m, Currency = "USD", Reason = "Scratched strap" };

        await recorder.RefundSucceededAsync(refund, TestContext.Current.CancellationToken);
        await recorder.RefundSucceededAsync(refund, TestContext.Current.CancellationToken);

        Assert.Equal(50m, Assert.Single(order.Refunds).Amount);
        Assert.Equal(OrderRefundStatus.PartiallyRefunded, order.RefundStatus);

        var note = Assert.Single(_timeline.Of(new RecordRef(OrderConstants.RecordKind, order.ItemId)));
        Assert.Equal("admin", note.AuthorName);
        Assert.Equal(TimelineConstants.Kinds.Event, note.Kind);
        Assert.Equal(TimelineVisibility.Internal, note.Visibility);
        Assert.Contains("Scratched strap", note.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pi_none")]
    [InlineData("pi_old")]
    public async Task AReturnsRefundThatCantBeSaved_SaysTheMoneyMayHaveGoneBack(string failing)
    {
        // Arrange: the save conflicts after the provider refunded a card, whether or not the refund then stopped.
        SplitOrder();
        var payments = new SplitPayments
        {
            OlderCardPaid = 25m,
            Answer = transactionId => transactionId == failing ? RefundStatus.Failed : RefundStatus.Succeeded,
        };
        var session = new Mock<ISession>();
        session
            .SetupSequence(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask)
            .ThrowsAsync(new ConcurrencyException(new Document()));
        var notifier = new RecordingNotifier();
        var controller = ReturnsPage(ApprovedReturn(), payments, session.Object, notifier);

        // Act
        await controller.Refund("return-1", 50m);

        // Assert
        Assert.Equal(("pi_new", 30m), payments.Requested[0]);
        Assert.Equal(NotifyType.Error, Assert.Single(notifier.Entries).Type);
        Assert.StartsWith("The money may already have gone back", Text(notifier), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReturnStepThatMovesNoMoney_StillSaysToTryAgain_WhenItCantBeSaved()
    {
        // Arrange
        SplitOrder();
        var session = new Mock<ISession>();
        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyException(new Document()));
        var notifier = new RecordingNotifier();
        var controller = ReturnsPage(ApprovedReturn(), new SplitPayments(), session.Object, notifier);

        // Act
        await controller.Reject("return-1", "Worn.");

        // Assert
        Assert.EndsWith("Nothing was recorded; try again.", Text(notifier), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APartlyRefundedReturn_CantBeDeclined()
    {
        // Arrange
        SplitOrder();
        var orderReturn = ApprovedReturn();
        orderReturn.RefundedAmount = 20m;
        var session = new Mock<ISession>();
        var notifier = new RecordingNotifier();
        var controller = ReturnsPage(orderReturn, new SplitPayments(), session.Object, notifier);

        // Act
        var declined = await Returns(new SplitPayments(), Mock.Of<IOrderReturnStore>(), session.Object).RejectAsync(orderReturn, "Worn.", "admin", TestContext.Current.CancellationToken);
        await controller.Reject("return-1", "Worn.");

        // Assert
        Assert.False(declined);
        Assert.Equal(OrderReturnStatus.Approved, orderReturn.Status);
        Assert.Null(orderReturn.StoreMessage);
        Assert.Equal("Part of this return was already refunded, so it can't be declined.", Text(notifier));
        session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task ThePlan_StopsAtATransactionThatCantBeRefunded_AsTheRefundDoes()
    {
        // Arrange: 30 on a card, 40 by bank transfer and 20 on a gift card.
        const string reason = "Nothing paid online for this transaction can be refunded.";
        var order = SplitOrder();
        var payments = new SplitPayments { TransactionPaid = 40m, TransactionAnswer = new TransactionCommandResult().Fail(reason) };
        var operations = Operations(payments.Build());

        // Act
        var plan = await ((IOrderRefundPlanner)operations).PlanRefundAsync(order, 90m, asStoreCredit: false, TestContext.Current.CancellationToken);
        var result = await operations.RefundAsync(order, 90m, "Damaged", restock: false, "admin", TestContext.Current.CancellationToken);

        // Assert: the gift card isn't in the plan, because the refund doesn't reach it.
        Assert.Equal((OrderRefundPortionKind.Payment, 30m), (Assert.Single(plan.Portions).Kind, plan.Portions[0].Amount));
        Assert.Equal((OrderRefundPortionKind.Transaction, 40m), (Assert.Single(plan.Skipped).Kind, plan.Skipped[0].Amount));
        Assert.Equal(reason, plan.StopReason);
        Assert.Equal(60m, plan.NotCovered);

        Assert.Equal(reason, result.Errors[0]);
        Assert.Equal(90m - plan.NotCovered, result.Refunded);
        Assert.Empty(payments.PutOnGiftCard);
    }

    [Fact]
    public async Task ThePlan_ReachesTheGiftCard_WhenTheTransactionCanBeRefunded()
    {
        // Arrange
        var payments = new SplitPayments { TransactionPaid = 40m };

        // Act
        var plan = await ((IOrderRefundPlanner)Operations(payments.Build())).PlanRefundAsync(SplitOrder(), 90m, asStoreCredit: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([30m, 40m, 20m], plan.Portions.Select(portion => portion.Amount));
        Assert.Empty(plan.Skipped);
        Assert.Null(plan.StopReason);
        Assert.Equal(0m, plan.NotCovered);
        Assert.Empty(payments.RefundedOnTransaction);
    }

    // The one message the page shows.
    private static string Text(RecordingNotifier notifier)
        => ((LocalizedHtmlString)Assert.Single(notifier.Entries).Message).Value;

    private static OrderReturn ApprovedReturn()
        => new() { ItemId = "return-1", OrderId = "order-1", Number = "RMA-1", Status = OrderReturnStatus.Approved, Currency = "USD" };

    private OrderReturnService Returns(SplitPayments payments, IOrderReturnStore store, ISession session)
        => new(
            store,
            _orders,
            OrderService(),
            [_handler],
            Operations(payments.Build()),
            new OrderReturnEmailSender(
                Mock.Of<ICommerceEmailSender>(),
                _orders,
                Mock.Of<IOrderLinkService>(),
                Mock.Of<ISiteService>(),
                HtmlEncoder.Default,
                new PassThroughLocalizer<OrderReturnEmailSender>()),
            new InMemoryNumberSequence(),
            Mock.Of<ISiteService>(),
            Clock(),
            session,
            _locks,
            new PassThroughLocalizer<OrderReturnService>());

    // The Returns page for staff who may manage orders, with what it doesn't need for a step left out.
    private ReturnsAdminController ReturnsPage(OrderReturn orderReturn, SplitPayments payments, ISession session, INotifier notifier)
    {
        var store = new Mock<IOrderReturnStore>();
        store.Setup(value => value.FindByIdAsync(orderReturn.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(orderReturn);

        return new ReturnsAdminController(
            store.Object,
            _orders,
            Returns(payments, store.Object, session),
            operations: null,
            locations: [],
            siteService: null,
            TestSecurity.Granting(OrderPermissions.ManageOrders),
            shapeFactory: null,
            notifier,
            session,
            Options.Create(new PagerOptions()),
            new PassThroughLocalizer<ReturnsAdminController>(),
            new PassThroughHtmlLocalizer<ReturnsAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin") } },
            Url = Mock.Of<IUrlHelper>(),
        };
    }

    private OrderService OrderService()
        => new(_orders, [_handler], new InMemoryNumberSequence(), _timeline, Clock(), NullLogger<OrderService>.Instance);

    private OrderOperationsService Operations(IServiceProvider services)
        => new(
            _orders,
            OrderService(),
            new OrderOperationScope(),
            confirmationSender: null,
            services.GetService<ICheckoutEngine>() ?? Mock.Of<ICheckoutEngine>(),
            services.GetService<ICheckoutTenderLedger>() ?? NoTenders(),
            services.GetService<ICheckoutRefundService>() ?? Mock.Of<ICheckoutRefundService>(),
            new OrderPayments(
                services.GetService<IPaymentAttemptStore>() ?? Mock.Of<IPaymentAttemptStore>(),
                services.GetService<IPaymentRefundStore>() ?? Mock.Of<IPaymentRefundStore>(),
                services.GetService<ICheckoutPaymentProviderResolver>() ?? Mock.Of<ICheckoutPaymentProviderResolver>(),
                services.GetService<ICheckoutSessionStore>() ?? new CrestApps.OrchardCore.Tests.Checkout.Fakes.InMemoryCheckoutSessionStore()),
            _locks,
            Mock.Of<ISession>(),
            Clock(),
            services,
            NullLogger<OrderOperationsService>.Instance,
            new PassThroughLocalizer<OrderOperationsService>());

    private static ICheckoutTenderLedger NoTenders()
    {
        var ledger = new Mock<ICheckoutTenderLedger>();
        ledger
            .Setup(value => value.GetRedeemedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        return ledger.Object;
    }

    private static ServiceProvider CardPaymentServices(List<RequestPaymentRefundContext> refunds)
    {
        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(value => value.GetBySessionAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PaymentAttempt { ItemId = "a1", SessionId = "session-1", State = PaymentAttemptState.Succeeded, TransactionId = "pi_1", ProviderKey = "test", ConfirmedAmount = 215m, ConfirmedTaxAmount = 21.50m, Currency = "USD", CreatedUtc = _now }]);

        var refundStore = new Mock<IPaymentRefundStore>();
        refundStore.Setup(value => value.GetByOriginalTransactionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var refundService = new Mock<ICheckoutRefundService>();
        refundService
            .Setup(value => value.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
            .Callback<RequestPaymentRefundContext, CancellationToken>((context, _) => refunds.Add(context))
            .ReturnsAsync((RequestPaymentRefundContext context, CancellationToken _) => new PaymentRefund { ItemId = "refund-" + refunds.Count, Status = RefundStatus.Succeeded, RefundGrossAmount = context.Amount ?? 0m, Currency = "USD" });

        return new ServiceCollection()
            .AddSingleton(attempts.Object)
            .AddSingleton(refundStore.Object)
            .AddSingleton(refundService.Object)
            .BuildServiceProvider();
    }

    private Order PaidOrder()
    {
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "261018-ABC123",
            Status = OrderStatus.Paid,
            Currency = "USD",
            Total = 236.50m,
            CheckoutSessionId = "session-1",
            CustomerEmail = "pat@example.test",
        };

        _orders.Orders.Add(order);

        return order;
    }

    // An order paid as SplitPayments says, with a total no refund in these tests reaches.
    private Order SplitOrder()
    {
        var order = PaidOrder();
        order.Total = 200m;

        return order;
    }

    private static CheckoutSession OrderCheckout(string sessionId, CheckoutSessionStatus status)
        => new() { SessionId = sessionId, ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1", Status = status, Currency = "USD" };

    private static PaymentAttempt SucceededPayment(string sessionId, string transactionId, decimal amount, decimal taxAmount = 0m, string providerKey = "card")
        => new()
        {
            ItemId = "attempt-" + transactionId,
            SessionId = sessionId,
            ProviderKey = providerKey,
            State = PaymentAttemptState.Succeeded,
            TransactionId = transactionId,
            ConfirmedAmount = amount,
            ConfirmedTaxAmount = taxAmount,
            Currency = "USD",
            CreatedUtc = _now,
        };

    private static OrderRefund Refund(string id, decimal amount)
        => new() { RefundId = id, Amount = amount, Currency = "USD", CreatedUtc = _now };

    private static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        return clock.Object;
    }

    /// <summary>
    /// The order's checkouts and their payments, with the real checkout engine and the order's own checkout handler, and what
    /// they recorded for the store and asked to be refunded.
    /// </summary>
    private sealed class CheckoutPayments
    {
        public CheckoutPayments(IOrderStore orders, IOrderService orderService, IClock clock, IDistributedLock locks)
        {
            var providers = new Mock<ICheckoutPaymentProviderResolver>();
            providers
                .Setup(value => value.GetProvider("card"))
                .Returns(new CrestApps.OrchardCore.Tests.Checkout.FakeCheckoutPaymentProvider("card", _ => new PaymentVerificationResult { Status = PaymentStatus.Succeeded }));

            var recorder = new Mock<IPaymentIssueRecorder>();
            recorder
                .Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
                .Callback<PaymentIssue, CancellationToken>((issue, _) => Issues.Add(issue))
                .ReturnsAsync(true);

            var refunds = new Mock<ICheckoutRefundService>();
            refunds
                .Setup(value => value.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
                .Returns(async (RequestPaymentRefundContext request, CancellationToken cancellationToken) =>
                {
                    RefundRequests.Add(request);

                    var refund = new PaymentRefund { OriginalTransactionId = request.OriginalTransactionId, OriginalAttemptId = "attempt-" + request.OriginalTransactionId, RefundGrossAmount = request.Amount ?? 0m, Status = RefundStatus.Succeeded, Currency = "USD" };
                    await Refunds.CreateAsync(refund, cancellationToken);

                    return refund;
                });

            var handler = new OrderCheckoutHandler(
                orders,
                orderService,
                [],
                Mock.Of<ICartStore>(),
                providers.Object,
                clock,
                NullLogger<OrderCheckoutHandler>.Instance,
                new PassThroughLocalizer<OrderCheckoutHandler>(),
                Attempts,
                recorder.Object,
                Refunds);

            var engine = new DefaultCheckoutEngine(
                Sessions,
                Attempts,
                providers.Object,
                Mock.Of<ICheckoutRecurringPaymentProviderResolver>(),
                new CheckoutReconciliationService(Attempts, providers.Object, clock, NullLogger<CheckoutReconciliationService>.Instance),
                refunds.Object,
                [handler],
                locks,
                Mock.Of<ISession>(),
                clock,
                NullLogger<DefaultCheckoutEngine>.Instance,
                paymentRecorders: new CheckoutPaymentRecorders(recorder.Object));

            Services = new ServiceCollection()
                .AddSingleton<ICheckoutSessionStore>(Sessions)
                .AddSingleton<IPaymentAttemptStore>(Attempts)
                .AddSingleton<IPaymentRefundStore>(Refunds)
                .AddSingleton(providers.Object)
                .AddSingleton(refunds.Object)
                .AddSingleton<ICheckoutEngine>(engine)
                .BuildServiceProvider();
        }

        public CrestApps.OrchardCore.Tests.Checkout.Fakes.InMemoryCheckoutSessionStore Sessions { get; } = new();

        public CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentAttemptStore Attempts { get; } = new();

        public CrestApps.OrchardCore.Tests.Checkout.InMemoryPaymentRefundStore Refunds { get; } = new();

        public List<PaymentIssue> Issues { get; } = [];

        public List<RequestPaymentRefundContext> RefundRequests { get; } = [];

        public ServiceProvider Services { get; }
    }

    /// <summary>
    /// What an order was paid with: 30 on a card, 20 on a gift card and, when set, an older card and a transaction. It
    /// keeps what each was asked to give back.
    /// </summary>
    private sealed class SplitPayments
    {
        public decimal OlderCardPaid { get; init; }

        public decimal TransactionPaid { get; init; }

        public Func<string, RefundStatus> Answer { get; init; } = _ => RefundStatus.Succeeded;

        public TransactionCommandResult TransactionAnswer { get; init; } = new();

        public List<PaymentRefund> Earlier { get; } = [];

        public List<(string TransactionId, decimal Amount)> Requested { get; } = [];

        public List<decimal> RefundedOnTransaction { get; } = [];

        public List<decimal> PutOnGiftCard { get; } = [];

        public ServiceProvider Build()
        {
            var paid = new List<PaymentAttempt> { Card("pi_new", 30m, _now) };

            if (OlderCardPaid > 0m)
            {
                paid.Add(Card("pi_old", OlderCardPaid, _now.AddDays(-1)));
            }

            var attempts = new Mock<IPaymentAttemptStore>();
            attempts
                .Setup(value => value.GetBySessionAsync("session-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(paid);

            var refundStore = new Mock<IPaymentRefundStore>();
            refundStore
                .Setup(value => value.GetByOriginalTransactionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string transactionId, CancellationToken _) => Earlier.Where(refund => refund.OriginalTransactionId == transactionId));

            var refundService = new Mock<ICheckoutRefundService>();
            refundService
                .Setup(value => value.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
                .Returns((RequestPaymentRefundContext context, CancellationToken _) =>
                {
                    Requested.Add((context.OriginalTransactionId, context.Amount ?? 0m));
                    var status = Answer(context.OriginalTransactionId);

                    return Task.FromResult(new PaymentRefund
                    {
                        Status = status,
                        FailureReason = status is RefundStatus.Failed or RefundStatus.Canceled ? "Card declined." : null,
                        RefundGrossAmount = context.Amount ?? 0m,
                        Currency = "USD",
                    });
                });

            var ledger = new Mock<ICheckoutTenderLedger>();
            ledger
                .Setup(value => value.GetRedeemedAsync("session-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync([new CheckoutTenderHold { ProviderKey = "gift-card", Description = "Gift card ending 4F2K", Currency = "USD", Amount = 20m }]);
            ledger
                .Setup(value => value.ReturnAsync("session-1", It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, decimal amount, string _, CancellationToken _) =>
                {
                    var returned = Math.Min(amount, 20m);
                    PutOnGiftCard.Add(returned);

                    return returned;
                });

            var transactions = new Mock<ITransactionStore>();
            transactions
                .Setup(value => value.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<TransactionQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PageResult<Transaction>
                {
                    Entries = TransactionPaid > 0m
                        ? [new Transaction { ItemId = "tx-1", Status = TransactionStatus.Paid, TotalAmount = TransactionPaid, AmountPaid = TransactionPaid, Currency = "USD" }]
                        : [],
                });

            var commands = new Mock<ITransactionCommandService>();
            commands
                .Setup(value => value.RefundAsync("tx-1", It.IsAny<decimal?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<string, decimal?, string, CancellationToken>((_, amount, _, _) => RefundedOnTransaction.Add(amount ?? 0m))
                .ReturnsAsync(TransactionAnswer);

            // What a refund would be refused with; one that failed after giving something back wasn't refused.
            commands
                .Setup(value => value.CheckRefundAsync("tx-1", It.IsAny<decimal?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(TransactionAnswer.Refunds.Count == 0 ? TransactionAnswer : new TransactionCommandResult());

            return new ServiceCollection()
                .AddSingleton(attempts.Object)
                .AddSingleton(refundStore.Object)
                .AddSingleton(refundService.Object)
                .AddSingleton(ledger.Object)
                .AddSingleton(transactions.Object)
                .AddSingleton(commands.Object)
                .BuildServiceProvider();
        }

        private static PaymentAttempt Card(string transactionId, decimal amount, DateTime createdUtc)
            => new()
            {
                ItemId = "attempt-" + transactionId,
                SessionId = "session-1",
                State = PaymentAttemptState.Succeeded,
                TransactionId = transactionId,
                ProviderKey = "test",
                ConfirmedAmount = amount,
                Currency = "USD",
                CreatedUtc = createdUtc,
            };
    }

    private sealed class RecordingHandler : OrderEventHandlerBase
    {
        public List<OrderRefundedContext> Refunds { get; } = [];

        public List<OrderCanceledContext> Cancels { get; } = [];

        public override Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
        {
            Refunds.Add(context);

            return Task.CompletedTask;
        }

        public override Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
        {
            Cancels.Add(context);

            return Task.CompletedTask;
        }
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
