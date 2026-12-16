using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Round 4 (Medium): canceling a subscription that waited for its first payment ended it at once, but its first transaction
/// stayed payable, so a buyer who paid it afterwards paid for nothing. The unpaid first transaction is canceled with it.
/// </summary>
public sealed class SubscriptionFirstCycleCancellationHandlerTests
{
    private static readonly DateTime _now = new(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly string _obligation = CheckoutObligations.Recurring(new BillingDurationKey(DurationType.Month, 1));

    [Fact]
    public async Task CancelingAnIncompleteOfflineSubscription_CancelsItsUnpaidFirstTransaction()
    {
        // Arrange
        var transaction = new Transaction { ItemId = "first-cycle", CheckoutSessionId = "session-1", ObligationId = _obligation, Status = TransactionStatus.Outstanding };
        var (handler, manager) = Create(transaction);

        // Act
        await handler.ChangedAsync(new SubscriptionLifecycleContext(CreateSubscription(SubscriptionStatus.Canceled), SubscriptionStatus.Incomplete, "customer"));

        // Assert
        Assert.Equal(TransactionStatus.Canceled, transaction.Status);
        Assert.Contains(transaction.Events, entry => entry.Type == TransactionEventType.Canceled);
        manager.Verify(value => value.UpdateAsync(transaction, It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Money already paid toward it, a subscription that was active, and an agreement a gateway bills (whose own cancel voids
    /// its invoice) are left alone.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Incomplete, 5, false)]
    [InlineData(SubscriptionStatus.Active, 0, false)]
    [InlineData(SubscriptionStatus.Incomplete, 0, true)]
    public async Task OtherCancellations_LeaveTheTransactionAlone(SubscriptionStatus previous, int amountPaid, bool gateway)
    {
        // Arrange
        var transaction = new Transaction { ItemId = "first-cycle", CheckoutSessionId = "session-1", ObligationId = _obligation, Status = TransactionStatus.Outstanding, AmountPaid = amountPaid };
        var (handler, manager) = Create(transaction);
        var subscription = CreateSubscription(SubscriptionStatus.Canceled);

        if (gateway)
        {
            subscription.ProviderKey = "Stripe";
            subscription.ProviderSubscriptionId = "sub_1";
        }

        // Act
        await handler.ChangedAsync(new SubscriptionLifecycleContext(subscription, previous, "customer"));

        // Assert
        Assert.Equal(TransactionStatus.Outstanding, transaction.Status);
        manager.Verify(value => value.UpdateAsync(It.IsAny<Transaction>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Subscription CreateSubscription(SubscriptionStatus status)
        => new()
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            ObligationId = _obligation,
            ProviderKey = "PayLater",
            ProviderSubscriptionId = "pay_later_ref_1",
            Status = status,
            CancellationReason = "Changed my mind.",
        };

    private static (SubscriptionFirstCycleCancellationHandler Handler, Mock<ITransactionManager> Manager) Create(Transaction transaction)
    {
        var manager = new Mock<ITransactionManager>();
        manager.Setup(value => value.GetByObligationAsync("session-1", _obligation, It.IsAny<CancellationToken>())).ReturnsAsync(transaction);

        return (new SubscriptionFirstCycleCancellationHandler(manager.Object, new FakePaymentProviderResolver("PayLater"), new TestClock(_now)), manager);
    }
}
