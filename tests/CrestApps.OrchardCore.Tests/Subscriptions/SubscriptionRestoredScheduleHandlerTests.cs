using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// The renewal sweep stops the schedule of an expired subscription for good, so one restored afterwards kept what it grants
/// and was never invoiced again. Restoring it starts the schedule again.
/// </summary>
public sealed class SubscriptionRestoredScheduleHandlerTests
{
    private static readonly DateTime _now = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task RestoringAnExpiredSubscription_InvoicesItsNextPeriodsAgain()
    {
        // Arrange
        var first = Cycle("plan", 1, canceled: false, nextCreated: true);
        var latest = Cycle("plan:cycle-2", 2, canceled: true);
        var other = Cycle("other-plan", 1, canceled: true);
        var (handler, manager) = Create(first, latest, other);
        Assert.Null(latest.Recurrence.GetNextCycleUtc());

        // Act
        await handler.ChangedAsync(new SubscriptionLifecycleContext(CreateSubscription(SubscriptionStatus.Active), SubscriptionStatus.Expired, "staff"));

        // Assert
        Assert.Equal(latest.Recurrence.PeriodEndUtc, latest.Recurrence.GetNextCycleUtc());
        Assert.Contains(latest.Events, entry => entry.Type == TransactionEventType.Note);
        Assert.True(other.Recurrence.Canceled);
        manager.Verify(value => value.UpdateAsync(latest, It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Once);
        manager.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Only an expired agreement that became active again, and only one billed here, starts its schedule again.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Expired, SubscriptionStatus.Expired, false)]
    [InlineData(SubscriptionStatus.PastDue, SubscriptionStatus.Active, false)]
    [InlineData(SubscriptionStatus.Expired, SubscriptionStatus.Active, true)]
    public async Task OtherChanges_LeaveTheScheduleStopped(SubscriptionStatus previous, SubscriptionStatus status, bool gateway)
    {
        // Arrange
        var latest = Cycle("plan", 1, canceled: true);
        var (handler, manager) = Create(latest);
        var subscription = CreateSubscription(status);

        if (gateway)
        {
            subscription.ProviderKey = "Stripe";
            subscription.ProviderSubscriptionId = "sub_1";
        }

        // Act
        await handler.ChangedAsync(new SubscriptionLifecycleContext(subscription, previous, "staff"));

        // Assert
        Assert.True(latest.Recurrence.Canceled);
        manager.VerifyNoOtherCalls();
    }

    private static Transaction Cycle(string obligationId, int number, bool canceled, bool nextCreated = false)
        => new()
        {
            ItemId = obligationId,
            CheckoutSessionId = "session-1",
            ObligationId = obligationId,
            Status = TransactionStatus.Paid,
            Recurrence = new TransactionRecurrence
            {
                BillingDuration = 1,
                DurationType = DurationType.Month,
                CycleNumber = number,
                PeriodStartUtc = _now.AddMonths(number - 3),
                PeriodEndUtc = _now.AddMonths(number - 2),
                Canceled = canceled,
                NextCycleCreated = nextCreated,
            },
        };

    private static Subscription CreateSubscription(SubscriptionStatus status)
        => new()
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            ObligationId = "plan",
            ProviderKey = "PayLater",
            ProviderSubscriptionId = "pay_later_ref_1",
            CyclesBilled = 2,
            CurrentPeriodEndUtc = _now.AddDays(1),
            Status = status,
        };

    private static (SubscriptionRestoredScheduleHandler Handler, Mock<ITransactionManager> Manager) Create(params Transaction[] transactions)
    {
        var store = new Mock<ITransactionStore>();
        store.Setup(value => value.GetByCheckoutSessionAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(transactions);
        var manager = new Mock<ITransactionManager>();

        return (new SubscriptionRestoredScheduleHandler(store.Object, manager.Object, new Mock<ISubscriptionManager>().Object, new FakePaymentProviderResolver("PayLater"), new TestClock(_now)), manager);
    }
}
