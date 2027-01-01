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
    /// A subscription restored while its trial runs goes back to its trial, not to active, and the first cycle after the
    /// trial has to be invoiced all the same.
    /// </summary>
    [Fact]
    public async Task RestoringAnExpiredSubscriptionInItsTrial_InvoicesItsFirstCycleAgain()
    {
        // Arrange
        var trialEnds = _now.AddDays(5);
        var first = TrialCycle(trialEnds, TransactionStatus.Outstanding, amountPaid: 0m, dueUtc: trialEnds);
        first.Recurrence.Canceled = true;
        var (handler, manager) = Create(first);

        // Act
        await handler.ChangedAsync(new SubscriptionLifecycleContext(CreateTrial(SubscriptionStatus.Trialing, trialEnds), SubscriptionStatus.Expired, "staff"));

        // Assert
        Assert.False(first.Recurrence.Canceled);
        Assert.Equal((trialEnds, trialEnds), (first.Recurrence.PeriodStartUtc, first.DueUtc));
        manager.Verify(value => value.UpdateAsync(first, It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The first cycle after a trial starts when the subscription is resumed, so what is still owed for it falls due as long
    /// after its new start as before. A balance paid in part kept its old due date, and was overdue the day it was resumed.
    /// A balance nothing is owed on keeps its dates.
    /// </summary>
    [Theory]
    [InlineData(TransactionStatus.Outstanding, 0, true)]
    [InlineData(TransactionStatus.PartiallyPaid, 4, true)]
    [InlineData(TransactionStatus.Failed, 0, true)]
    [InlineData(TransactionStatus.Pending, 0, true)]
    [InlineData(TransactionStatus.Paid, 10, false)]
    [InlineData(TransactionStatus.Canceled, 0, false)]
    [InlineData(TransactionStatus.Refunded, 10, false)]
    public async Task ResumingAfterTheTrialEnded_MovesTheDueDateOfABalanceStillOwed(TransactionStatus status, int amountPaid, bool moves)
    {
        // Arrange: the trial ended ten days ago, while the subscription was paused, and the balance was due three days later.
        var trialEnded = _now.AddDays(-10);
        var due = trialEnded.AddDays(3);
        var first = TrialCycle(trialEnded, status, amountPaid, due);
        first.BecameOverdueUtc = due.AddDays(1);
        var (handler, _) = Create(first);
        var subscription = CreateTrial(SubscriptionStatus.Active, trialEnded);
        subscription.CurrentPeriodEndUtc = _now;

        // Act
        await handler.ChangedAsync(new SubscriptionLifecycleContext(subscription, SubscriptionStatus.Paused, "staff"));

        // Assert
        Assert.Equal((_now, _now.AddMonths(1)), (first.Recurrence.PeriodStartUtc, first.Recurrence.PeriodEndUtc));
        Assert.Equal(moves ? _now.AddDays(3) : due, first.DueUtc);
        Assert.Equal(moves ? null : due.AddDays(1), first.BecameOverdueUtc);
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

    // The first cycle of a subscription bought with a trial: recorded when it was bought, for the period after the trial.
    private static Transaction TrialCycle(DateTime trialEndsUtc, TransactionStatus status, decimal amountPaid, DateTime dueUtc)
    {
        var transaction = Cycle("plan", 1, canceled: false);

        transaction.Status = status;
        transaction.TotalAmount = 10m;
        transaction.AmountPaid = amountPaid;
        transaction.DueUtc = dueUtc;
        transaction.Recurrence.PeriodStartUtc = trialEndsUtc;
        transaction.Recurrence.PeriodEndUtc = trialEndsUtc.AddMonths(1);

        return transaction;
    }

    private static Subscription CreateTrial(SubscriptionStatus status, DateTime trialEndsUtc)
    {
        var subscription = CreateSubscription(status);

        subscription.CyclesBilled = 0;
        subscription.TrialEndsUtc = trialEndsUtc;
        subscription.CurrentPeriodEndUtc = trialEndsUtc;

        return subscription;
    }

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
