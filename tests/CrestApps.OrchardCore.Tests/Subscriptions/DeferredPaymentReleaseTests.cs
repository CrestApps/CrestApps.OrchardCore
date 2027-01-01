using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// SEC-C5: what was bought with a promise to pay is held back until the money arrives. These pin the two handlers that
/// release it when its transaction is paid: the site waiting to be created, and the order whose downloads and
/// memberships wait.
/// </summary>
public sealed class DeferredPaymentReleaseTests
{
    private static readonly DateTime _now = new(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ASiteAwaitingPayment_BecomesDue_WhenItsTransactionIsPaid()
    {
        // Arrange
        var store = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var handler = CreateTenantHandler(store);
        var transaction = new Transaction { CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime };

        // Act: a payment toward it that does not settle it yet changes nothing.
        await handler.StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.PartiallyPaid, TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, Assert.Single(store.Jobs).Status);

        await handler.StatusChangedAsync(transaction, TransactionStatus.PartiallyPaid, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        var job = Assert.Single(store.Jobs);
        Assert.Equal(TenantProvisioningStatus.Pending, job.Status);
        Assert.Null(job.NextAttemptUtc);
    }

    /// <summary>
    /// SEC-C5: a site sold with a plan waits for the plan's own obligation. Pay Later records one transaction per
    /// obligation, so paying the checkout's small one-time balance must not create a site whose plan is unpaid.
    /// </summary>
    [Fact]
    public async Task ASiteSoldWithAPlan_WaitsForThePlansObligation_NotTheOneTimeBalance()
    {
        // Arrange
        var planObligation = CheckoutObligations.Recurring(new BillingDurationKey(DurationType.Month, 1));
        var store = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var subscriptions = new InMemorySubscriptionStore(new Subscription
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            ObligationId = planObligation,
            Status = SubscriptionStatus.Incomplete,
        });
        var handler = CreateTenantHandler(store, subscriptions);

        // Act: the one-time balance is paid.
        await handler.StatusChangedAsync(new Transaction { CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime }, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert: the site still waits.
        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, Assert.Single(store.Jobs).Status);

        // Act: the plan's first cycle is paid.
        await handler.StatusChangedAsync(new Transaction { CheckoutSessionId = "session-1", ObligationId = planObligation }, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Pending, Assert.Single(store.Jobs).Status);
    }

    [Fact]
    public async Task ASiteThatIsNotAwaitingPayment_IsLeftAlone()
    {
        // Arrange
        var store = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.Succeeded,
        });
        var handler = CreateTenantHandler(store);

        // Act
        await handler.StatusChangedAsync(new Transaction { CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime }, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Succeeded, Assert.Single(store.Jobs).Status);
    }

    /// <summary>
    /// Round 2, #7: a Pay Later balance turned into installments cancels the site's transaction, and the installment
    /// payments carry no checkout of the site, so a buyer who paid every installment never got the site.
    /// </summary>
    [Fact]
    public async Task ASiteWhoseBalanceBecameAnInstallmentPlan_IsReleased_WhenTheLastInstallmentIsPaid()
    {
        // Arrange
        var jobs = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var transactions = new FakeTransactionStore(new Transaction
        {
            ItemId = "source",
            CheckoutSessionId = "session-1",
            ObligationId = CheckoutObligations.OneTime,
            Status = TransactionStatus.Canceled,
        });
        var plans = new InMemoryInstallmentPlanStore();

        await plans.CreateAsync(new InstallmentPlan
        {
            ItemId = "plan-1",
            SourceTransactionId = "source",
            Status = InstallmentPlanStatus.Active,
            Payments =
            [
                new InstallmentPlanPayment { Number = 1, TransactionId = "installment-1", Status = InstallmentPaymentStatus.Paid },
                new InstallmentPlanPayment { Number = 2, TransactionId = "installment-2", Status = InstallmentPaymentStatus.Due },
            ],
        }, TestContext.Current.CancellationToken);

        var handler = CreateTenantHandler(jobs, transactions: transactions, plans: plans);

        Transaction Installment(string id) => new()
        {
            ItemId = id,
            ReferenceType = SubscriptionConstants.InstallmentPlans.ReferenceType,
            ReferenceId = "plan-1",
            Status = TransactionStatus.Paid,
        };

        // Act: an installment that isn't the last changes nothing.
        await handler.StatusChangedAsync(Installment("installment-1"), TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, Assert.Single(jobs.Jobs).Status);

        await handler.StatusChangedAsync(Installment("installment-2"), TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(TenantProvisioningStatus.Pending, Assert.Single(jobs.Jobs).Status);
    }

    /// <summary>
    /// Round 2, #7: staff can ask for a waiting job to be checked again, but that releases only a site that is paid for.
    /// </summary>
    [Fact]
    public async Task CheckingAWaitingJobAgain_ReleasesOnlyAPaidSite()
    {
        // Arrange
        var job = new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.AwaitingPayment,
        };
        var jobs = new InMemoryTenantProvisioningJobStore(job);
        var transaction = new Transaction
        {
            ItemId = "site",
            CheckoutSessionId = "session-1",
            ObligationId = CheckoutObligations.OneTime,
            Status = TransactionStatus.Outstanding,
        };
        var release = CreateRelease(jobs, new FakeTransactionStore(transaction));

        // Act
        var whileUnpaid = await release.ReleaseByStaffAsync(job, TestContext.Current.CancellationToken);

        transaction.Status = TransactionStatus.Paid;

        var oncePaid = await release.ReleaseByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((SiteReleaseResult.NotPaid, SiteReleaseResult.Queued), (whileUnpaid, oncePaid));
        Assert.Equal(TenantProvisioningStatus.Pending, job.Status);
    }

    /// <summary>
    /// Round 3 (Medium): a payment that arrived after the site's subscription ended released the site anyway; the
    /// transition that ended the subscription had found no site to suspend, so the site then ran unbilled. The job is
    /// given up instead.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Expired)]
    [InlineData(SubscriptionStatus.Canceled)]
    public async Task ASiteWhoseSubscriptionEnded_IsGivenUp_WhenItsTransactionIsPaidLate(SubscriptionStatus ended)
    {
        // Arrange
        var planObligation = CheckoutObligations.Recurring(new BillingDurationKey(DurationType.Month, 1));
        var jobs = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            ProtectedAdminPassword = "protected",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var subscriptions = new InMemorySubscriptionStore(new Subscription
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            ObligationId = planObligation,
            Status = ended,
            CurrentPeriodEndUtc = _now.AddDays(-1),
        });
        var handler = CreateTenantHandler(jobs, subscriptions);

        // Act
        await handler.StatusChangedAsync(new Transaction { CheckoutSessionId = "session-1", ObligationId = planObligation }, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        var job = Assert.Single(jobs.Jobs);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.Null(job.ProtectedAdminPassword);
        Assert.False(string.IsNullOrEmpty(job.LastError));
    }

    /// <summary>
    /// Round 3 (Medium): a site waiting for its payment holds its name until its subscription ends; then the job is given
    /// up, and the name is free again.
    /// </summary>
    [Fact]
    public async Task ASiteWaitingForPayment_IsGivenUp_WhenItsSubscriptionEnds()
    {
        // Arrange
        var jobs = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var subscription = new Subscription
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            Status = SubscriptionStatus.Incomplete,
            CurrentPeriodEndUtc = _now.AddMonths(1),
        };
        var handler = new TenantProvisioningSubscriptionEndedHandler(CreateRelease(jobs, subscriptions: new InMemorySubscriptionStore(subscription)));

        // Act: canceling at period end leaves paid time to run, so the site still waits.
        subscription.Status = SubscriptionStatus.Canceled;
        await handler.ChangedAsync(new SubscriptionLifecycleContext(subscription, SubscriptionStatus.Incomplete));

        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, Assert.Single(jobs.Jobs).Status);

        subscription.Status = SubscriptionStatus.Expired;
        subscription.CurrentPeriodEndUtc = _now;
        await handler.ChangedAsync(new SubscriptionLifecycleContext(subscription, SubscriptionStatus.Canceled));

        // Assert
        Assert.Equal(TenantProvisioningStatus.Abandoned, Assert.Single(jobs.Jobs).Status);
    }

    private static TenantProvisioningPaymentReceivedHandler CreateTenantHandler(
        InMemoryTenantProvisioningJobStore jobs,
        InMemorySubscriptionStore subscriptions = null,
        FakeTransactionStore transactions = null,
        InMemoryInstallmentPlanStore plans = null)
        => new(CreateRelease(jobs, transactions, subscriptions, plans));

    private static TenantProvisioningPaymentRelease CreateRelease(
        InMemoryTenantProvisioningJobStore jobs,
        FakeTransactionStore transactions = null,
        InMemorySubscriptionStore subscriptions = null,
        InMemoryInstallmentPlanStore plans = null,
        IPaymentIssueRecorder issues = null)
    {
        transactions ??= new FakeTransactionStore();

        return new(
            jobs,
            [transactions],
            new SubscriptionManager(subscriptions ?? new InMemorySubscriptionStore(), [], NullLogger<CatalogManager<Subscription>>.Instance),
            plans is null ? [] : [plans],
            issues ?? Mock.Of<IPaymentIssueRecorder>(),
            TestSoldSitePayments.Create(transactions, plans),
            Mock.Of<IShellHost>(),
            new TestClock(_now));
    }

    /// <summary>
    /// Round 4 (Medium): a site waiting for its payment held its name until its subscription ended, and a site bought once has
    /// no subscription to end. A balance canceled or written off with nothing left to pay for the site now gives it up.
    /// </summary>
    [Theory]
    [InlineData(TransactionStatus.Canceled)]
    [InlineData(TransactionStatus.Abandoned)]
    public async Task ASiteBoughtOnce_IsGivenUp_WhenItsBalanceCanNoLongerBePaid(TransactionStatus closed)
    {
        // Arrange
        var jobs = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            ProtectedAdminPassword = "protected",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var balance = new Transaction { ItemId = "site", CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime, Status = closed };
        var release = CreateRelease(jobs, new FakeTransactionStore(balance));

        // Act
        var givenUp = await release.AbandonUnpayableAsync(balance, TestContext.Current.CancellationToken);

        // Assert
        var job = Assert.Single(jobs.Jobs);
        Assert.True(givenUp);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.Null(job.ProtectedAdminPassword);
        Assert.False(string.IsNullOrEmpty(job.LastError));
    }

    /// <summary>
    /// A balance an installment plan replaced is canceled too, but the plan still pays for the site, so it keeps waiting.
    /// </summary>
    [Fact]
    public async Task ASiteWhoseCanceledBalanceAnInstallmentPlanReplaced_KeepsWaiting()
    {
        // Arrange
        var jobs = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var balance = new Transaction { ItemId = "site", CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime, Status = TransactionStatus.Canceled };
        var plans = new InMemoryInstallmentPlanStore();

        await plans.CreateAsync(new InstallmentPlan { ItemId = "plan-1", SourceTransactionId = "site", Status = InstallmentPlanStatus.Active }, TestContext.Current.CancellationToken);

        var release = CreateRelease(jobs, new FakeTransactionStore(balance), plans: plans);

        // Act
        var givenUp = await release.AbandonUnpayableAsync(balance, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(givenUp);
        Assert.Equal(TenantProvisioningStatus.AwaitingPayment, Assert.Single(jobs.Jobs).Status);
    }

    /// <summary>
    /// Round 4 (Medium): staff had no way to give up a site waiting for a payment that will never come.
    /// </summary>
    [Fact]
    public async Task StaffCanAbandonASiteWaitingForItsPayment()
    {
        // Arrange
        var job = new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            ProtectedAdminPassword = "protected",
            Status = TenantProvisioningStatus.AwaitingPayment,
        };
        var jobs = new InMemoryTenantProvisioningJobStore(job);
        var release = CreateRelease(jobs);

        Assert.True(TenantProvisioningJobActions.CanAbandon(job));

        // Act
        var result = await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteAbandonResult.Abandoned, result);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
        Assert.Null(job.ProtectedAdminPassword);
        Assert.False(TenantProvisioningJobActions.CanAbandon(job));
        Assert.Equal(SiteAbandonResult.NotAllowed, await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Issue 1799: staff could give up a waiting site that was paid for already, such as when the payment was recorded while
    /// the Sites feature was off. The payment is looked for first, and a site that is paid for is queued instead.
    /// </summary>
    [Fact]
    public async Task AbandoningAWaitingSiteThatIsPaidFor_QueuesItInstead()
    {
        // Arrange
        var job = new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            ProtectedAdminPassword = "protected",
            Status = TenantProvisioningStatus.AwaitingPayment,
        };
        var balance = new Transaction { ItemId = "site", CheckoutSessionId = "session-1", ObligationId = CheckoutObligations.OneTime, Status = TransactionStatus.Paid };
        var release = CreateRelease(new InMemoryTenantProvisioningJobStore(job), new FakeTransactionStore(balance));

        // Act
        var result = await release.AbandonByStaffAsync(job, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SiteAbandonResult.Queued, result);
        Assert.Equal(TenantProvisioningStatus.Pending, job.Status);
        Assert.Equal("protected", job.ProtectedAdminPassword);
        Assert.Null(job.LastError);
        Assert.Equal(TransactionStatus.Paid, balance.Status);
    }

    /// <summary>
    /// A job was given up because its subscription had ended, although its site is there. Once the subscription is restored
    /// its payments are due, but the customer still doesn't have the site: staff are told, and not to refund them.
    /// </summary>
    [Fact]
    public async Task APaymentOfARestoredSubscription_WhoseSiteIsNotRecorded_AsksStaffToRecordTheSite()
    {
        // Arrange
        var obligation = CheckoutObligations.Recurring(new BillingDurationKey(DurationType.Month, 1));
        var job = new TenantProvisioningJob { ItemId = "job-1", CheckoutSessionId = "session-1", TenantName = "shop1" };
        TenantProvisioningPaymentRelease.MarkSubscriptionEnded(job, _now, siteExists: true);

        var subscription = new Subscription { ItemId = "subscription-1", CheckoutSessionId = "session-1", ObligationId = obligation, Status = SubscriptionStatus.Active };
        var issues = new List<PaymentIssue>();
        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder.Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => issues.Add(issue))
            .ReturnsAsync(true);
        var release = CreateRelease(new InMemoryTenantProvisioningJobStore(job), subscriptions: new InMemorySubscriptionStore(subscription), issues: recorder.Object);

        // Act
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(
            new Transaction { ItemId = "next-cycle", CheckoutSessionId = "session-1", ObligationId = obligation, AmountPaid = 20m, Currency = "USD", Status = TransactionStatus.Paid },
            TransactionStatus.Outstanding,
            TransactionStatus.Paid,
            TestContext.Current.CancellationToken);

        // Assert
        var recorded = Assert.Single(issues);
        Assert.Contains("Don't refund it.", recorded.Message);
        Assert.Contains("'Mark as created'", recorded.Message);
        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);
    }

    /// <summary>
    /// Round 4 (Medium): canceling a subscription that waited for its first payment gave up its site, and a payment that
    /// arrived afterwards was kept with nothing built and nothing recorded. It is recorded as a payment issue now, also when
    /// a site is there that its job couldn't record.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APaymentForASiteAlreadyGivenUp_IsRecordedAsAPaymentIssue(bool siteExists)
    {
        // Arrange
        var planObligation = CheckoutObligations.Recurring(new BillingDurationKey(DurationType.Month, 1));
        var jobs = new InMemoryTenantProvisioningJobStore(new TenantProvisioningJob
        {
            ItemId = "job-1",
            CheckoutSessionId = "session-1",
            TenantName = "shop1",
            Status = TenantProvisioningStatus.AwaitingPayment,
        });
        var subscription = new Subscription
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            ObligationId = planObligation,
            Status = SubscriptionStatus.Canceled,
            CurrentPeriodEndUtc = _now.AddMinutes(-1),
        };
        var subscriptions = new InMemorySubscriptionStore(subscription);
        var issues = new List<PaymentIssue>();
        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder.Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => issues.Add(issue))
            .ReturnsAsync(true);
        var release = CreateRelease(jobs, subscriptions: subscriptions, issues: recorder.Object);

        await new TenantProvisioningSubscriptionEndedHandler(release).ChangedAsync(new SubscriptionLifecycleContext(subscription, SubscriptionStatus.Incomplete));

        var job = Assert.Single(jobs.Jobs);

        Assert.Equal(TenantProvisioningStatus.Abandoned, job.Status);

        if (siteExists)
        {
            TenantProvisioningPaymentRelease.MarkSubscriptionEnded(job, _now, siteExists: true);
        }

        // Act: the buyer pays the first cycle anyway.
        await new TenantProvisioningPaymentReceivedHandler(release).StatusChangedAsync(
            new Transaction { ItemId = "first-cycle", CheckoutSessionId = "session-1", ObligationId = planObligation, AmountPaid = 20m, Currency = "USD", Status = TransactionStatus.Paid },
            TransactionStatus.Outstanding,
            TransactionStatus.Paid,
            TestContext.Current.CancellationToken);

        // Assert
        var recorded = Assert.Single(issues);
        Assert.Equal(PaymentIssueKinds.PaymentNotApplied, recorded.Kind);
        Assert.Contains(siteExists ? "The site exists." : "so the site was not created.", recorded.Message);
        Assert.Equal(("Transaction", "first-cycle", 20m), (recorded.ReferenceType, recorded.ReferenceId, recorded.Amount));
        Assert.Equal(TenantProvisioningStatus.Abandoned, Assert.Single(jobs.Jobs).Status);
    }

    [Fact]
    public async Task AnOrderPaidLater_DeliversWhatItHeldBack_WhenItsTransactionIsPaid_Once()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", Status = OrderStatus.Paid, PaymentDeferred = true };
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var settled = new List<string>();
        var orderHandler = new Mock<IOrderEventHandler>();
        orderHandler.Setup(value => value.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .Callback((OrderPaidContext context, CancellationToken _) => settled.Add(context.Order.ItemId))
            .Returns(Task.CompletedTask);

        var handler = new OrderPaymentSettledTransactionHandler(orders.Object, new FakeTransactionStore(), [orderHandler.Object], new TestClock(_now), NullLogger<OrderPaymentSettledTransactionHandler>.Instance, new PassThroughStringLocalizer<OrderPaymentSettledTransactionHandler>());
        var transaction = new Transaction { ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = "order-1" };

        Assert.False(order.IsPaymentCollected);

        // Act
        await handler.StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);
        await handler.StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(order.IsPaymentCollected);
        Assert.Equal(_now, order.PaymentSettledUtc);
        Assert.Equal(["order-1"], settled);
    }

    [Fact]
    public async Task AnOrderPaidLater_KeepsWhatItHeldBack_UntilEveryBalanceOfTheOrderIsPaid()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", Status = OrderStatus.Paid, PaymentDeferred = true };
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var settled = new List<string>();
        var orderHandler = new Mock<IOrderEventHandler>();
        orderHandler.Setup(value => value.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .Callback((OrderPaidContext context, CancellationToken _) => settled.Add(context.Order.ItemId))
            .Returns(Task.CompletedTask);

        var purchase = new Transaction
        {
            ItemId = "purchase",
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
            CheckoutSessionId = "session-1",
            TotalAmount = 500m,
            Status = TransactionStatus.Outstanding,
        };

        var plan = new Transaction
        {
            ItemId = "plan",
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
            CheckoutSessionId = "session-1",
            TotalAmount = 5m,
            Status = TransactionStatus.Outstanding,
            Recurrence = new TransactionRecurrence { CycleNumber = 1 },
        };

        var transactions = new FakeTransactionStore(purchase, plan);
        var handler = new OrderPaymentSettledTransactionHandler(orders.Object, transactions, [orderHandler.Object], new TestClock(_now), NullLogger<OrderPaymentSettledTransactionHandler>.Instance, new PassThroughStringLocalizer<OrderPaymentSettledTransactionHandler>());

        // Act
        plan.Status = TransactionStatus.Paid;
        await handler.StatusChangedAsync(plan, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        var collectedAfterPlan = order.IsPaymentCollected;

        purchase.Status = TransactionStatus.Paid;
        await handler.StatusChangedAsync(purchase, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(collectedAfterPlan);
        Assert.True(order.IsPaymentCollected);
        Assert.Equal(["order-1"], settled);
    }

    /// <summary>
    /// Round 4: a trial plan's first debt is cycle 1 and outstanding until the trial ends, so a 500.00 download paid in
    /// full was held back until then. Only balances owed now hold the order; a period that hasn't begun is not owed yet.
    /// </summary>
    [Fact]
    public async Task AnOrderPaidLater_DeliversThePurchase_WhenTheOnlyOtherBalanceIsATrialsFutureFirstDebt()
    {
        // Arrange
        var (order, settled, handler, purchase, plan) = CreateOrderWithPlan();
        plan.Recurrence.PeriodStartUtc = _now.AddDays(14);
        plan.DueUtc = _now.AddDays(14);

        // Act
        purchase.Status = TransactionStatus.Paid;
        await handler.StatusChangedAsync(purchase, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(order.IsPaymentCollected);
        Assert.Equal(["order-1"], settled);
    }

    /// <summary>
    /// Round 4: a balance that failed or was abandoned will never be paid, so it no longer holds back what was paid for.
    /// </summary>
    [Theory]
    [InlineData(TransactionStatus.Failed)]
    [InlineData(TransactionStatus.Abandoned)]
    public async Task AnOrderPaidLater_DeliversThePurchase_WhenTheOtherBalanceWillNeverBePaid(TransactionStatus planStatus)
    {
        // Arrange
        var (order, settled, handler, purchase, plan) = CreateOrderWithPlan();
        plan.Status = planStatus;

        // Act
        purchase.Status = TransactionStatus.Paid;
        await handler.StatusChangedAsync(purchase, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(order.IsPaymentCollected);
        Assert.Equal(["order-1"], settled);
    }

    /// <summary>
    /// Round 4: the handler reacted only to a payment. A purchase paid while the plan's first debt was owed waited for that
    /// debt, and when the plan was then canceled (or the debt failed) nothing released the purchase. The end of the last
    /// balance still owed now releases it, once something was paid.
    /// </summary>
    [Theory]
    [InlineData(TransactionStatus.Canceled)]
    [InlineData(TransactionStatus.Failed)]
    public async Task AnOrderPaidLater_DeliversThePurchase_WhenTheBalanceItWaitedOnEndsUnpaid(TransactionStatus planEnd)
    {
        // Arrange
        var (order, settled, handler, purchase, plan) = CreateOrderWithPlan();

        purchase.Status = TransactionStatus.Paid;
        await handler.StatusChangedAsync(purchase, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        var collectedWhilePlanOwed = order.IsPaymentCollected;

        // Act
        plan.Status = planEnd;
        await handler.StatusChangedAsync(plan, TransactionStatus.Outstanding, planEnd, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(collectedWhilePlanOwed);
        Assert.True(order.IsPaymentCollected);
        Assert.Equal(["order-1"], settled);
    }

    [Fact]
    public async Task AnOrderPaidLater_IsNotDelivered_WhenEveryBalanceEndsUnpaid()
    {
        // Arrange
        var (order, settled, handler, purchase, plan) = CreateOrderWithPlan();
        purchase.Status = TransactionStatus.Canceled;

        // Act
        plan.Status = TransactionStatus.Canceled;
        await handler.StatusChangedAsync(plan, TransactionStatus.Outstanding, TransactionStatus.Canceled, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(order.IsPaymentCollected);
        Assert.Empty(settled);
    }

    /// <summary>
    /// Review of round 4: when the purchase's own balance ended unpaid, the plan's paid first period was taken as the
    /// payment, and the purchase was delivered though nobody paid for it.
    /// </summary>
    [Theory]
    [InlineData(TransactionStatus.Failed)]
    [InlineData(TransactionStatus.Abandoned)]
    [InlineData(TransactionStatus.Canceled)]
    public async Task AnOrderPaidLater_IsNotDelivered_WhenThePurchaseEndsUnpaid_ThoughThePlanWasPaid(TransactionStatus purchaseEnd)
    {
        // Arrange
        var (order, settled, handler, purchase, plan) = CreateOrderWithPlan();

        plan.Status = TransactionStatus.Paid;
        await handler.StatusChangedAsync(plan, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Act
        purchase.Status = purchaseEnd;
        await handler.StatusChangedAsync(purchase, TransactionStatus.Outstanding, purchaseEnd, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(order.IsPaymentCollected);
        Assert.Empty(settled);
    }

    [Fact]
    public async Task AnOrderPaidLater_IsNotDelivered_WhenThePlanIsPaidAfterThePurchaseFailed()
    {
        // Arrange
        var (order, settled, handler, purchase, plan) = CreateOrderWithPlan();
        purchase.Status = TransactionStatus.Failed;

        // Act
        plan.Status = TransactionStatus.Paid;
        await handler.StatusChangedAsync(plan, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(order.IsPaymentCollected);
        Assert.Empty(settled);
    }

    private static (Order Order, List<string> Settled, OrderPaymentSettledTransactionHandler Handler, Transaction Purchase, Transaction Plan) CreateOrderWithPlan()
    {
        var order = new Order { ItemId = "order-1", Status = OrderStatus.Paid, PaymentDeferred = true };
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var settled = new List<string>();
        var orderHandler = new Mock<IOrderEventHandler>();
        orderHandler.Setup(value => value.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .Callback((OrderPaidContext context, CancellationToken _) => settled.Add(context.Order.ItemId))
            .Returns(Task.CompletedTask);

        var purchase = new Transaction
        {
            ItemId = "purchase",
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
            CheckoutSessionId = "session-1",
            TotalAmount = 500m,
            Status = TransactionStatus.Outstanding,
        };

        var plan = new Transaction
        {
            ItemId = "plan",
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = "order-1",
            CheckoutSessionId = "session-1",
            TotalAmount = 5m,
            Status = TransactionStatus.Outstanding,
            Recurrence = new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now },
        };

        var handler = new OrderPaymentSettledTransactionHandler(orders.Object, new FakeTransactionStore(purchase, plan), [orderHandler.Object], new TestClock(_now), NullLogger<OrderPaymentSettledTransactionHandler>.Instance, new PassThroughStringLocalizer<OrderPaymentSettledTransactionHandler>());

        return (order, settled, handler, purchase, plan);
    }
}
