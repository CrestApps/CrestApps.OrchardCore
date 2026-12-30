using CrestApps.Core.Services;
using CrestApps.OrchardCore.PayLater.Models;
using CrestApps.OrchardCore.PayLater.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// Pay Later has no gateway keeping a recurring agreement's schedule, so this sweep is the only thing that
/// invoices the next period. These tests pin the two behaviors that matter: a period that has ended is
/// billed, and no period is ever billed twice.
/// </summary>
public sealed class PayLaterRenewalBackgroundTaskTests
{
    private static readonly DateTime _now = new(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task DoWorkAsync_WhenTheBillingPeriodHasEnded_CreatesTheNextCycle()
    {
        // Arrange
        var store = new FakeTransactionStore();
        await store.CreateAsync(CreateRecurringTransaction(periodEndUtc: _now.AddDays(-1)), TestContext.Current.CancellationToken);

        var (task, services) = CreateTask(store);

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, store.Transactions.Count);

        var next = store.Transactions.Single(t => t.Recurrence.CycleNumber == 2);

        Assert.Equal(TransactionStatus.Outstanding, next.Status);
        Assert.Equal(50m, next.Amount);
        Assert.Equal(54m, next.TotalAmount);
        Assert.Equal(0m, next.AmountPaid);
        Assert.Equal("ob-1:cycle-2", next.ObligationId);
        Assert.Equal(_now.AddDays(-1), next.Recurrence.PeriodStartUtc);
        Assert.Equal(_now.AddDays(-1).AddMonths(1), next.Recurrence.PeriodEndUtc);
        Assert.Equal(_now.AddDays(-1).AddDays(30), next.DueUtc);
    }

    /// <summary>
    /// Running the sweep twice must not invoice the same period twice. The source's spawned flag is what
    /// makes that true, and it is exactly what a retry or a second node would race on.
    /// </summary>
    [Fact]
    public async Task DoWorkAsync_RunTwice_CreatesEachCycleOnce()
    {
        // Arrange
        var store = new FakeTransactionStore();
        await store.CreateAsync(CreateRecurringTransaction(periodEndUtc: _now.AddDays(-1)), TestContext.Current.CancellationToken);

        var (task, services) = CreateTask(store);

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, store.Transactions.Count);
    }

    /// <summary>
    /// A period that has not ended yet is not billed early, and an agreement that reached its agreed number
    /// of cycles stops rather than billing forever.
    /// </summary>
    [Theory]
    [InlineData(30, 12)]
    [InlineData(-1, 1)]
    public async Task DoWorkAsync_WhenTheAgreementIsNotDue_CreatesNothing(int periodEndOffsetDays, int cycleLimit)
    {
        // Arrange
        var store = new FakeTransactionStore();

        var transaction = CreateRecurringTransaction(periodEndUtc: _now.AddDays(periodEndOffsetDays));
        transaction.Recurrence.CycleLimit = cycleLimit;

        await store.CreateAsync(transaction, TestContext.Current.CancellationToken);

        var (task, services) = CreateTask(store);

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(store.Transactions);
    }

    /// <summary>
    /// A canceled agreement stops billing. Continuing to invoice someone who canceled is the worst failure
    /// this sweep could have.
    /// </summary>
    [Fact]
    public async Task DoWorkAsync_WhenTheAgreementIsCanceled_CreatesNothing()
    {
        // Arrange
        var store = new FakeTransactionStore();

        var transaction = CreateRecurringTransaction(periodEndUtc: _now.AddDays(-1));
        transaction.Recurrence.Canceled = true;

        await store.CreateAsync(transaction, TestContext.Current.CancellationToken);

        var (task, services) = CreateTask(store);

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(store.Transactions);
    }

    /// <summary>
    /// SEC-C5: with no payment terms (<c>NetTermDays = 0</c>) a renewal had no due date, and a transaction without one never
    /// becomes overdue, so after the first payment the agreement never lapsed. It is now due on the first day of the
    /// period it bills.
    /// </summary>
    [Fact]
    public async Task DoWorkAsync_WithNoPaymentTerms_DatesTheNextCycleOnItsFirstDay()
    {
        // Arrange
        var store = new FakeTransactionStore();
        await store.CreateAsync(CreateRecurringTransaction(periodEndUtc: _now.AddDays(-1)), TestContext.Current.CancellationToken);

        var (task, services) = CreateTask(store, netTermDays: 0);

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        var next = store.Transactions.Single(t => t.Recurrence.CycleNumber == 2);

        Assert.Equal(_now.AddDays(-1), next.DueUtc);
    }

    /// <summary>
    /// SEC-C5: the sweep asked nothing about the subscription a transaction bills, so one still waiting for its first
    /// payment (incomplete) was invoiced again every cycle, and a canceled one kept being invoiced. A subscription that
    /// waits holds the schedule; one that ended stops it.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Incomplete, false, false, false)]
    [InlineData(SubscriptionStatus.Paused, false, false, false)]
    [InlineData(SubscriptionStatus.Canceled, false, false, true)]
    [InlineData(SubscriptionStatus.Expired, false, false, true)]
    [InlineData(SubscriptionStatus.Active, true, false, true)]
    [InlineData(SubscriptionStatus.Active, false, true, false)]
    [InlineData(SubscriptionStatus.PastDue, false, true, false)]
    public async Task DoWorkAsync_FollowsTheSubscriptionItBills(SubscriptionStatus status, bool cancelAtPeriodEnd, bool renews, bool stops)
    {
        // Arrange
        var store = new FakeTransactionStore();
        await store.CreateAsync(CreateRecurringTransaction(periodEndUtc: _now.AddDays(-1)), TestContext.Current.CancellationToken);

        var subscriptions = new InMemorySubscriptionStore(new Subscription
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            ObligationId = "ob-1",
            Status = status,
            CancelAtPeriodEnd = cancelAtPeriodEnd,
        });
        var manager = new SubscriptionManager(subscriptions, [], NullLogger<CatalogManager<Subscription>>.Instance);

        var (task, services) = CreateTask(store, filter: new SubscriptionTransactionRenewalFilter(manager));

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(renews ? 2 : 1, store.Transactions.Count);
        Assert.Equal(stops, store.Transactions.Single(t => t.ItemId == "transaction-1").Recurrence.Canceled);
    }

    /// <summary>
    /// A subscription paused for three months and resumed was invoiced for each of those months, one a sweep. Only the period
    /// that starts when it is resumed is invoiced.
    /// </summary>
    [Fact]
    public async Task DoWorkAsync_AfterAPause_InvoicesOnlyThePeriodThatStartsWhenItIsResumed()
    {
        // Arrange
        var store = new FakeTransactionStore();
        await store.CreateAsync(CreateRecurringTransaction(periodEndUtc: _now.AddMonths(-3)), TestContext.Current.CancellationToken);

        var manager = await ResumeAsync(store, cyclesBilled: 1, periodEndUtc: _now.AddMonths(-3));

        // The sweep leaves a period a minute, so it runs an hour after the subscription was resumed.
        var (task, services) = CreateTask(store, filter: new SubscriptionTransactionRenewalFilter(manager), now: _now.AddHours(1));

        // Act
        for (var sweep = 0; sweep < 5; sweep++)
        {
            await task.DoWorkAsync(services, TestContext.Current.CancellationToken);
        }

        // Assert
        var next = Assert.Single(store.Transactions, transaction => transaction.ItemId != "transaction-1");
        Assert.Equal(_now, next.Recurrence.PeriodStartUtc);
        Assert.Equal(_now.AddMonths(1), next.Recurrence.PeriodEndUtc);
        Assert.Equal(2, next.Recurrence.CycleNumber);

        // An invoice prints the period its balance covers, which the time off is no part of.
        Assert.Equal(_now.AddMonths(-3), store.Transactions.Single(transaction => transaction.ItemId == "transaction-1").Recurrence.PeriodEndUtc);
    }

    /// <summary>
    /// A trial's first balance is recorded when it is bought. When the trial ended during the pause, that balance is for the
    /// period that starts when the subscription is resumed, so nothing more is invoiced yet and it isn't overdue already.
    /// </summary>
    [Fact]
    public async Task DoWorkAsync_AfterAPauseThatOutlastedTheTrial_BillsTheFirstPeriodFromTheDayItIsResumed()
    {
        // Arrange
        var trialEnd = _now.AddMonths(-3);
        var store = new FakeTransactionStore();
        var first = CreateRecurringTransaction(periodEndUtc: trialEnd.AddMonths(1));
        first.Status = TransactionStatus.Outstanding;
        first.AmountPaid = 0m;
        first.DueUtc = trialEnd.AddDays(10);
        first.BecameOverdueUtc = trialEnd.AddDays(11);
        await store.CreateAsync(first, TestContext.Current.CancellationToken);

        var manager = await ResumeAsync(store, cyclesBilled: 0, periodEndUtc: trialEnd);
        var (task, services) = CreateTask(store, filter: new SubscriptionTransactionRenewalFilter(manager), now: _now.AddHours(1));

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        var balance = Assert.Single(store.Transactions);
        Assert.Equal(_now, balance.Recurrence.PeriodStartUtc);
        Assert.Equal(_now.AddMonths(1), balance.Recurrence.PeriodEndUtc);
        Assert.Equal(_now.AddDays(10), balance.DueUtc);
        Assert.Null(balance.BecameOverdueUtc);
    }

    /// <summary>
    /// A subscription restored three months after it expired was invoiced for each of those months, every invoice overdue at
    /// once. Only the period that starts on the day it is restored is invoiced, whether or not the sweep had stopped its
    /// schedule yet.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DoWorkAsync_AfterARestore_InvoicesOnlyThePeriodThatStartsWhenItIsRestored(bool stopped)
    {
        // Arrange
        var store = new FakeTransactionStore();
        var paid = CreateRecurringTransaction(periodEndUtc: _now.AddMonths(-3));
        paid.Recurrence.Canceled = stopped;
        await store.CreateAsync(paid, TestContext.Current.CancellationToken);

        var manager = await ResumeAsync(store, cyclesBilled: 1, periodEndUtc: _now.AddMonths(-3), status: SubscriptionStatus.Expired);
        var (task, services) = CreateTask(store, filter: new SubscriptionTransactionRenewalFilter(manager), now: _now.AddHours(1));

        // Act
        for (var sweep = 0; sweep < 5; sweep++)
        {
            await task.DoWorkAsync(services, TestContext.Current.CancellationToken);
        }

        // Assert
        var next = Assert.Single(store.Transactions, transaction => transaction.ItemId != "transaction-1");
        Assert.Equal(_now, next.Recurrence.PeriodStartUtc);
        Assert.Equal(2, next.Recurrence.CycleNumber);
        Assert.True(next.DueUtc > _now);
        Assert.Equal(_now.AddMonths(-3), paid.Recurrence.PeriodEndUtc);

        var subscription = await manager.FindByIdAsync("subscription-1", TestContext.Current.CancellationToken);
        Assert.Equal(1, subscription.CyclesBilled);
        Assert.Equal(_now, subscription.NextBillingUtc);
    }

    /// <summary>
    /// An invoice made during the grace period bills a cycle the subscription hasn't counted. The subscription follows it when
    /// it is restored: a period already invoiced isn't billed again, and a fixed term gets no cycle too many.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Expired, 10, 10)]
    [InlineData(SubscriptionStatus.Expired, -40, 0)]
    [InlineData(SubscriptionStatus.Paused, 10, 10)]
    [InlineData(SubscriptionStatus.Paused, -40, 0)]
    public async Task Restoring_FollowsTheCycleInvoicedDuringTheGracePeriod(SubscriptionStatus status, int invoicedPeriodEndDays, int expectedNextBillingDays)
    {
        // Arrange
        var invoicedEnd = _now.AddDays(invoicedPeriodEndDays);
        var store = new FakeTransactionStore();
        var second = CreateRecurringTransaction(periodEndUtc: invoicedEnd);
        second.ObligationId = "ob-1:cycle-2";
        second.Recurrence.CycleNumber = 2;
        second.Recurrence.Canceled = status == SubscriptionStatus.Expired;
        await store.CreateAsync(second, TestContext.Current.CancellationToken);

        // Act
        var manager = await ResumeAsync(store, cyclesBilled: 1, periodEndUtc: second.Recurrence.PeriodStartUtc, status);

        // Assert
        var subscription = await manager.FindByIdAsync("subscription-1", TestContext.Current.CancellationToken);
        Assert.Equal(2, subscription.CyclesBilled);
        Assert.Equal(second.Recurrence.PeriodStartUtc, subscription.CurrentPeriodStartUtc);
        Assert.Equal(_now.AddDays(expectedNextBillingDays), subscription.CurrentPeriodEndUtc);
        Assert.Equal(_now.AddDays(expectedNextBillingDays), subscription.NextBillingUtc);
        Assert.Equal(_now.AddDays(expectedNextBillingDays), second.Recurrence.GetNextCycleUtc());
        Assert.Equal(invoicedEnd, second.Recurrence.PeriodEndUtc);
        Assert.Equal(expectedNextBillingDays > 0, subscription.Events[^1].Type == SubscriptionEventType.Changed);
    }

    /// <summary>
    /// A subscription can expire during its trial, when a fee bought with it stays unpaid. Its first period starts on the day
    /// it is restored when the trial is over by then, and at the end of the trial otherwise.
    /// </summary>
    [Theory]
    [InlineData(-6, 0)]
    [InlineData(20, 20)]
    public async Task Restoring_ASubscriptionThatExpiredDuringItsTrial_StartsItsFirstPeriodWithItsFirstBalance(int trialEndDays, int expectedDays)
    {
        // Arrange
        var trialEnd = _now.AddDays(trialEndDays);
        var store = new FakeTransactionStore();
        var first = CreateRecurringTransaction(periodEndUtc: trialEnd.AddMonths(1));
        first.Recurrence.PeriodStartUtc = trialEnd;
        await store.CreateAsync(first, TestContext.Current.CancellationToken);

        // Act
        var manager = await ResumeAsync(store, cyclesBilled: 0, periodEndUtc: trialEnd, SubscriptionStatus.Expired, subscription =>
        {
            subscription.TrialEndsUtc = trialEnd;
            subscription.CurrentPeriodStartUtc = trialEnd.AddDays(-14);
            subscription.CurrentPeriodEndUtc = trialEnd.AddDays(-4);
        });

        // Assert
        var subscription = await manager.FindByIdAsync("subscription-1", TestContext.Current.CancellationToken);
        Assert.Equal(0, subscription.CyclesBilled);
        Assert.Equal(_now.AddDays(expectedDays), subscription.NextBillingUtc);
        Assert.Equal(_now.AddDays(expectedDays), first.Recurrence.PeriodStartUtc);
    }

    // Resumes a Pay Later subscription through the real lifecycle service and its schedule handler.
    private static async Task<SubscriptionManager> ResumeAsync(
        FakeTransactionStore store,
        int cyclesBilled,
        DateTime periodEndUtc,
        SubscriptionStatus status = SubscriptionStatus.Paused,
        Action<Subscription> configure = null)
    {
        var subscription = new Subscription
        {
            ItemId = "subscription-1",
            CheckoutSessionId = "session-1",
            ObligationId = "ob-1",
            ProviderKey = PayLaterCheckoutPaymentProvider.ProcessorKey,
            BilledOffline = true,
            Status = status,
            BillingDuration = 1,
            DurationType = DurationType.Month,
            CyclesBilled = cyclesBilled,
            CurrentPeriodStartUtc = periodEndUtc.AddMonths(-1),
            CurrentPeriodEndUtc = periodEndUtc,
        };
        configure?.Invoke(subscription);

        var manager = new SubscriptionManager(
            new InMemorySubscriptionStore(subscription),
            [],
            NullLogger<CatalogManager<Subscription>>.Instance);
        var providers = new FakePaymentProviderResolver(PayLaterCheckoutPaymentProvider.ProcessorKey);
        var service = new DefaultSubscriptionLifecycleService(
            manager,
            new LocalLock(NullLogger<LocalLock>.Instance),
            SiteServiceFactory.Create(new SubscriptionSettings()),
            new TestClock(_now),
            [new SubscriptionRestoredScheduleHandler(store, TransactionManagerFactory.Create(store), manager, providers, new TestClock(_now))],
            NullLogger<DefaultSubscriptionLifecycleService>.Instance,
            providers);

        await service.ResumeAsync("subscription-1", TestContext.Current.CancellationToken);

        return manager;
    }

    private static Transaction CreateRecurringTransaction(DateTime periodEndUtc)
        => new()
        {
            ItemId = "transaction-1",
            Title = "Membership",
            Source = PayLaterCheckoutPaymentProvider.ProcessorKey,
            OwnerId = "owner-1",
            ReferenceType = "order",
            ReferenceId = "ref-1",
            CheckoutSessionId = "session-1",
            ObligationId = "ob-1",
            Currency = "USD",
            Amount = 50m,
            TaxAmount = 4m,
            TotalAmount = 54m,
            AmountPaid = 54m,
            Status = TransactionStatus.Paid,
            CreatedUtc = periodEndUtc.AddMonths(-1),
            UpdatedUtc = periodEndUtc.AddMonths(-1),
            Recurrence = new TransactionRecurrence
            {
                BillingDuration = 1,
                DurationType = DurationType.Month,
                PeriodStartUtc = periodEndUtc.AddMonths(-1),
                PeriodEndUtc = periodEndUtc,
                CycleNumber = 1,
                CycleLimit = 12,
                CycleAmount = 50m,
                CycleTaxAmount = 4m,
            },
        };

    private static (PayLaterRenewalBackgroundTask Task, IServiceProvider Services) CreateTask(FakeTransactionStore store, int netTermDays = 30, ITransactionRenewalFilter filter = null, DateTime? now = null)
    {
        var services = new ServiceCollection();

        services.AddLogging();

        if (filter is not null)
        {
            services.AddSingleton(filter);
        }

        services.AddSingleton<ITransactionManager>(TransactionManagerFactory.Create(store));
        services.AddSingleton(SiteServiceFactory.Create(new PayLaterSettings { NetTermDays = netTermDays }));
        services.AddSingleton<IDistributedLock, LocalLock>();
        services.AddSingleton<IClock>(new TestClock(now ?? _now));
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).Returns<DateTimeOffset>(Task.FromResult);
        services.AddSingleton(localClock.Object);
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));

        var task = new PayLaterRenewalBackgroundTask(NullLogger<PayLaterRenewalBackgroundTask>.Instance);

        return (task, services.BuildServiceProvider());
    }
}
