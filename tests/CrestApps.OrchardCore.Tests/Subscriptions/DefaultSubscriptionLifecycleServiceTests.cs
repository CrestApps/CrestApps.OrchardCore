using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Locking;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// The lifecycle service is the only place a subscription changes state, and its callers genuinely race: a
/// gateway webhook, a nightly sweep, an operator, and the customer can all arrive at once. These tests pin
/// the outcomes that cost money if they go wrong: never billing a cycle twice, never taking away access a
/// customer paid for, and never reviving an agreement somebody canceled.
/// </summary>
public sealed class DefaultSubscriptionLifecycleServiceTests
{
    private static readonly DateTime _now = new(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task RecordRenewalAsync_AdvancesThePeriodAndSchedulesTheNextCycle()
    {
        // Arrange
        var (service, store) = CreateService(CreateSubscription());
        var periodStart = _now;

        // Act
        var subscription = await service.RecordRenewalAsync("sub-1", periodStart, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(2, subscription.CyclesBilled);
        Assert.Equal(periodStart, subscription.CurrentPeriodStartUtc);
        Assert.Equal(periodStart.AddMonths(1), subscription.CurrentPeriodEndUtc);
        Assert.Equal(periodStart.AddMonths(1), subscription.NextBillingUtc);
        Assert.Contains(subscription.Events, e => e.Type == SubscriptionEventType.Renewed);
        Assert.Single(store.Subscriptions);
    }

    /// <summary>
    /// A webhook and the renewal sweep both report the same cycle. Applying it twice would move the
    /// customer a whole period ahead and skip a payment.
    /// </summary>
    [Fact]
    public async Task RecordRenewalAsync_ForTheSameCycleTwice_AdvancesOnce()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());
        var periodStart = _now;

        // Act
        await service.RecordRenewalAsync("sub-1", periodStart, cancellationToken: TestContext.Current.CancellationToken);
        var subscription = await service.RecordRenewalAsync("sub-1", periodStart, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, subscription.CyclesBilled);
        Assert.Equal(periodStart.AddMonths(1), subscription.CurrentPeriodEndUtc);
    }

    /// <summary>
    /// An agreement sold for a fixed number of cycles must stop scheduling a next bill once it has billed
    /// them all, even though this cycle succeeded.
    /// </summary>
    [Fact]
    public async Task RecordRenewalAsync_WhenTheAgreedCyclesAreReached_StopsScheduling()
    {
        // Arrange
        var subscription = CreateSubscription();

        subscription.BillingCycleLimit = 2;

        var (service, _) = CreateService(subscription);

        // Act
        var updated = await service.RecordRenewalAsync("sub-1", _now, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, updated.CyclesBilled);
        Assert.Null(updated.NextBillingUtc);
    }

    [Fact]
    public async Task MarkPastDueAsync_StartsTheGraceWindow()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        // Act
        var subscription = await service.MarkPastDueAsync("sub-1", "The card was declined.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.PastDue, subscription.Status);
        Assert.Equal(_now, subscription.PastDueSinceUtc);
        Assert.Equal(_now.AddDays(7), subscription.GraceEndsUtc);
        Assert.True(subscription.IsCurrent(_now));
    }

    /// <summary>
    /// A second failure inside the same window must not restart the grace clock, or a customer whose card
    /// keeps failing would keep access indefinitely.
    /// </summary>
    [Fact]
    public async Task MarkPastDueAsync_Twice_DoesNotRestartTheGraceWindow()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        await service.MarkPastDueAsync("sub-1", "First failure.", TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.MarkPastDueAsync("sub-1", "Second failure.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_now.AddDays(7), subscription.GraceEndsUtc);
        Assert.Single(subscription.Events, e => e.Type == SubscriptionEventType.PaymentFailed);
    }

    /// <summary>
    /// A customer who cancels mid-cycle keeps the access they already paid for. Ending it immediately would
    /// take away what they bought.
    /// </summary>
    [Fact]
    public async Task CancelAsync_AtPeriodEnd_KeepsAccessUntilThePaidPeriodEnds()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        // Act
        var subscription = await service.CancelAsync("sub-1", atPeriodEnd: true, "The customer canceled.", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Canceled, subscription.Status);
        Assert.True(subscription.CancelAtPeriodEnd);
        Assert.Null(subscription.NextBillingUtc);
        Assert.Equal(_now.AddDays(20), subscription.CurrentPeriodEndUtc);
        Assert.True(subscription.IsCurrent(_now));
        Assert.False(subscription.IsCurrent(_now.AddDays(21)));
    }

    [Fact]
    public async Task CancelAsync_Immediately_EndsAccessNow()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        // Act
        var subscription = await service.CancelAsync("sub-1", atPeriodEnd: false, "Fraud.", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_now, subscription.CurrentPeriodEndUtc);
        Assert.False(subscription.IsCurrent(_now.AddSeconds(1)));
    }

    /// <summary>
    /// A provider status arriving after a local cancellation must not restart billing for a customer who
    /// already left.
    /// </summary>
    [Fact]
    public async Task SyncFromProviderAsync_DoesNotReviveACanceledSubscription()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        await service.CancelAsync("sub-1", atPeriodEnd: true, "The customer canceled.", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext
        {
            Status = SubscriptionStatus.Active,
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Canceled, subscription.Status);
    }

    /// <summary>
    /// A gateway that suspends collection still reports the agreement as active, so an unrelated change
    /// arriving afterwards must not be read as "the provider resumed it".
    /// </summary>
    /// <remarks>
    /// Live testing found this the hard way: suspending an agreement produced a provider notification, the
    /// notification synchronized the status back to active, and billing quietly resumed while the admin said
    /// it had been suspended.
    /// </remarks>
    [Fact]
    public async Task SyncFromProviderAsync_DoesNotResumeAPausedSubscription()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        await service.PauseAsync("sub-1", "Suspended by an administrator.", TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext
        {
            Status = SubscriptionStatus.Active,
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Paused, subscription.Status);
    }

    /// <summary>
    /// A provider that really did end the agreement still wins over a local suspension: there is nothing
    /// left to resume.
    /// </summary>
    [Fact]
    public async Task SyncFromProviderAsync_LetsTheProviderEndAPausedSubscription()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        await service.PauseAsync("sub-1", "Suspended by an administrator.", TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext
        {
            Status = SubscriptionStatus.Canceled,
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Canceled, subscription.Status);
    }

    /// <summary>
    /// A synchronization names the gateway it came from, which is what stops a handler from sending the
    /// change straight back and undoing what the gateway just reported.
    /// </summary>
    [Fact]
    public async Task SyncFromProviderAsync_TellsHandlersWhichGatewayReportedIt()
    {
        // Arrange
        var recorder = new RecordingLifecycleHandler();
        var (service, _) = CreateService(CreateSubscription(), recorder);

        // Act
        await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext
        {
            Status = SubscriptionStatus.PastDue,
            Source = "Stripe",
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Stripe", Assert.Single(recorder.Contexts).Source);
    }

    [Fact]
    public async Task SyncFromProviderAsync_AppliesThePeriodTheProviderReports()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());
        var providerPeriodEnd = _now.AddDays(45);

        // Act
        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext
        {
            CurrentPeriodEndUtc = providerPeriodEnd,
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(providerPeriodEnd, subscription.CurrentPeriodEndUtc);
        Assert.Equal(providerPeriodEnd, subscription.NextBillingUtc);
    }

    [Fact]
    public async Task ExpireAsync_EndsTheAgreementAndStopsBilling()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        // Act
        var subscription = await service.ExpireAsync("sub-1", "The grace period elapsed.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Expired, subscription.Status);
        Assert.Null(subscription.NextBillingUtc);
        Assert.False(subscription.IsCurrent(_now));
    }

    [Fact]
    public async Task ResumeAsync_ReturnsAPastDueSubscriptionToActive()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        await service.MarkPastDueAsync("sub-1", "The card was declined.", TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Null(subscription.PastDueSinceUtc);
        Assert.Null(subscription.GraceEndsUtc);
    }

    /// <summary>
    /// A subscription restored while its trial still ran became active, though nothing was billed yet: the store counted a
    /// paying subscriber, and the customer no longer saw the trial they were in.
    /// </summary>
    [Theory]
    [InlineData(SubscriptionStatus.Paused, 5, 0, SubscriptionStatus.Trialing)]
    [InlineData(SubscriptionStatus.PastDue, 5, 0, SubscriptionStatus.Trialing)]
    [InlineData(SubscriptionStatus.Expired, 5, 0, SubscriptionStatus.Trialing)]
    [InlineData(SubscriptionStatus.Paused, -5, 0, SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue, -5, 0, SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.Expired, -5, 0, SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.Paused, 5, 1, SubscriptionStatus.Active)]
    public async Task ResumeAsync_ReturnsToTheTrialOnlyWhileItRunsAndNothingWasBilled(SubscriptionStatus status, int trialEndsInDays, int cyclesBilled, SubscriptionStatus expected)
    {
        // Arrange
        var trialEnds = _now.AddDays(trialEndsInDays);
        var seed = CreateSubscription();
        seed.ProviderKey = "PayLater";
        seed.Status = status;
        seed.CyclesBilled = cyclesBilled;
        seed.CurrentPeriodStartUtc = trialEnds.AddDays(-14);
        seed.TrialEndsUtc = trialEnds;
        seed.CurrentPeriodEndUtc = status == SubscriptionStatus.Expired && trialEndsInDays > 0 ? _now : trialEnds;
        seed.NextBillingUtc = null;
        var (service, _) = CreateService(seed);

        // Act
        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, subscription.Status);

        if (expected == SubscriptionStatus.Trialing)
        {
            Assert.Equal((trialEnds, trialEnds), (subscription.CurrentPeriodEndUtc, subscription.NextBillingUtc));
        }
    }

    [Fact]
    public async Task MutatingAnUnknownSubscription_ReturnsNull()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        // Act & Assert
        Assert.Null(await service.CancelAsync("missing", atPeriodEnd: true, "n/a", cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Final security review (Lows): canceling a suspended agreement "at period end" made it current again until then, so
    /// the subscriber undid an operator's suspension, and switched their sold site back on, by pressing Cancel.
    /// </summary>
    [Fact]
    public async Task CancelAsync_AtPeriodEndOnAPausedSubscription_EndsAccessNow()
    {
        var seed = CreateSubscription();
        seed.Status = SubscriptionStatus.Paused;
        var (service, _) = CreateService(seed);

        var subscription = await service.CancelAsync("sub-1", atPeriodEnd: true, "Canceled by the subscriber.", "owner-1", TestContext.Current.CancellationToken);

        Assert.Equal(SubscriptionStatus.Canceled, subscription.Status);
        Assert.False(subscription.CancelAtPeriodEnd);
        Assert.Equal(_now, subscription.CurrentPeriodEndUtc);
        Assert.False(subscription.IsCurrent(_now.AddSeconds(1)));
    }

    /// <summary>
    /// M11 (final security review): an offline agreement the sweep expired, whose overdue invoice was paid late, could not
    /// be restored by anybody. Round 3 (High): Pay Later records a generated reference for every agreement, so one with a
    /// reference is offline too; only the provider's capability tells it from a gateway's.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("pay_later_ref_1")]
    public async Task ResumeAsync_AnExpiredOfflineSubscription_ReturnsItToActive(string reference)
    {
        var seed = CreateSubscription();
        seed.ProviderKey = "PayLater";
        seed.ProviderSubscriptionId = reference;
        seed.Status = SubscriptionStatus.Expired;
        seed.NextBillingUtc = null;
        var (service, _) = CreateService(seed);

        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(subscription.CurrentPeriodEndUtc, subscription.NextBillingUtc);
    }

    /// <summary>
    /// Expiring cuts the period short, but the invoices follow the whole period, so the restored agreement does too.
    /// </summary>
    [Fact]
    public async Task ResumeAsync_AnExpiredSubscription_GivesItsWholePeriodBack()
    {
        var seed = CreateSubscription();
        seed.ProviderKey = "PayLater";
        var (service, _) = CreateService(seed);

        var expired = await service.ExpireAsync("sub-1", "The grace period elapsed.", TestContext.Current.CancellationToken);
        Assert.Equal(_now, expired.CurrentPeriodEndUtc);

        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        Assert.Equal(subscription.CurrentPeriodStartUtc.AddMonths(1), subscription.CurrentPeriodEndUtc);
        Assert.Equal(subscription.CurrentPeriodEndUtc, subscription.NextBillingUtc);
    }

    /// <summary>
    /// The time a subscription was expired is not billed: one whose period is over starts the next on the day it is restored.
    /// </summary>
    [Fact]
    public async Task ResumeAsync_AnExpiredSubscriptionWhosePeriodIsOver_StartsItsNextPeriodNow()
    {
        // Arrange
        var seed = CreateSubscription();
        seed.ProviderKey = "PayLater";
        seed.Status = SubscriptionStatus.Expired;
        seed.CurrentPeriodStartUtc = _now.AddMonths(-4);
        seed.CurrentPeriodEndUtc = _now.AddMonths(-4).AddDays(7);
        seed.NextBillingUtc = null;
        var (service, _) = CreateService(seed);

        // Act
        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(_now, subscription.CurrentPeriodEndUtc);
        Assert.Equal(_now, subscription.NextBillingUtc);
        Assert.Equal(1, subscription.CyclesBilled);
    }

    /// <summary>
    /// A subscription that billed every cycle it was sold for has nothing left to bill, so restoring it once its last
    /// period is over gave it away. While that period runs, a late payment still brings it back, and the sweep ends it after.
    /// </summary>
    [Theory]
    [InlineData(-40, SubscriptionStatus.Expired)]
    [InlineData(-10, SubscriptionStatus.Active)]
    public async Task ResumeAsync_AFinishedFixedTerm_IsRestoredOnlyWhileItsLastPeriodRuns(int periodStartedDays, SubscriptionStatus expected)
    {
        var seed = CreateSubscription();
        seed.ProviderKey = "PayLater";
        seed.BillingCycleLimit = 1;
        seed.CurrentPeriodStartUtc = _now.AddDays(periodStartedDays);
        seed.CurrentPeriodEndUtc = _now.AddDays(-1);
        seed.NextBillingUtc = null;
        seed.Status = SubscriptionStatus.Expired;
        var (service, _) = CreateService(seed);

        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        Assert.Equal(expected, subscription.Status);
        Assert.Equal(expected == SubscriptionStatus.Active ? seed.CurrentPeriodStartUtc.AddMonths(1) : null, subscription.NextBillingUtc);
    }

    /// <summary>
    /// A gateway owns the schedule of the agreements it bills, so one it no longer bills is not made active here, and an
    /// agreement the customer canceled stays over.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ResumeAsync_AnExpiredGatewayOrCanceledSubscription_IsRefused(bool gateway, bool canceled)
    {
        var seed = CreateSubscription();
        seed.ProviderSubscriptionId = gateway ? "sub_stripe_1" : null;
        seed.CanceledUtc = canceled ? _now.AddDays(-30) : null;
        seed.Status = SubscriptionStatus.Expired;
        var (service, _) = CreateService(seed);

        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        Assert.Equal(SubscriptionStatus.Expired, subscription.Status);
    }

    /// <summary>
    /// Round 3 (High): canceling "at period end" ended at once only a paused agreement. One never paid for became canceled
    /// with a whole cycle ahead, which counts as current, and one past due ran past its grace window to the end of a period
    /// it had not paid for.
    /// </summary>
    [Fact]
    public async Task CancelAsync_AtPeriodEnd_AnIncompleteSubscription_EndsAtOnce()
    {
        // Arrange
        var seed = CreateSubscription();
        seed.Status = SubscriptionStatus.Incomplete;
        var (service, _) = CreateService(seed);

        // Act
        var subscription = await service.CancelAsync("sub-1", atPeriodEnd: true, "Changed my mind.", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Canceled, subscription.Status);
        Assert.False(subscription.CancelAtPeriodEnd);
        Assert.False(subscription.IsCurrent(_now.AddSeconds(1)));
    }

    [Fact]
    public async Task CancelAsync_AtPeriodEnd_APastDueSubscription_EndsWhenItsGraceDoes()
    {
        // Arrange
        var seed = CreateSubscription();
        seed.Status = SubscriptionStatus.PastDue;
        seed.PastDueSinceUtc = _now.AddDays(-2);
        seed.GraceEndsUtc = _now.AddDays(5);
        var (service, _) = CreateService(seed);

        // Act
        var subscription = await service.CancelAsync("sub-1", atPeriodEnd: true, "Leaving.", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Canceled, subscription.Status);
        Assert.Equal(_now.AddDays(5), subscription.CurrentPeriodEndUtc);
        Assert.False(subscription.IsCurrent(_now.AddDays(6)));
    }

    /// <summary>
    /// Round 4 (High): the cancel capped a past-due agreement at its grace end, and the gateway's update webhook that
    /// followed put back the full unpaid period, so the subscription stayed current for the whole cycle.
    /// </summary>
    [Fact]
    public async Task SyncFromProviderAsync_AfterAPastDueCancel_KeepsTheGraceEnd()
    {
        // Arrange
        var seed = CreateSubscription();
        seed.Status = SubscriptionStatus.PastDue;
        seed.PastDueSinceUtc = _now.AddDays(-2);
        seed.GraceEndsUtc = _now.AddDays(5);
        var (service, _) = CreateService(seed);

        await service.CancelAsync("sub-1", atPeriodEnd: true, "Leaving.", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext
        {
            CurrentPeriodEndUtc = _now.AddDays(20),
            CancelAtPeriodEnd = true,
            Source = "Stripe",
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_now.AddDays(5), subscription.CurrentPeriodEndUtc);
        Assert.False(subscription.IsCurrent(_now.AddDays(6)));
    }

    /// <summary>
    /// The provider may still end a canceled subscription sooner than this site would.
    /// </summary>
    [Fact]
    public async Task SyncFromProviderAsync_ACanceledSubscription_TakesAnEarlierEnd()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());

        await service.CancelAsync("sub-1", atPeriodEnd: true, "Leaving.", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext
        {
            CurrentPeriodEndUtc = _now.AddDays(3),
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_now.AddDays(3), subscription.CurrentPeriodEndUtc);
    }

    /// <summary>
    /// Round 4 (High): a provider sync can make an agreement past due before a failed payment is recorded here, so it has no
    /// grace end, and canceling it at period end then skipped the cap and ran to the end of the unpaid period.
    /// </summary>
    [Fact]
    public async Task CancelAsync_AtPeriodEnd_APastDueSubscriptionWithNoGraceEnd_EndsWithTheGraceWindow()
    {
        // Arrange
        var seed = CreateSubscription();
        seed.Status = SubscriptionStatus.PastDue;
        seed.PastDueSinceUtc = null;
        seed.GraceEndsUtc = null;
        var (service, _) = CreateService(seed);

        // Act
        var subscription = await service.CancelAsync("sub-1", atPeriodEnd: true, "Leaving.", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_now.AddDays(7), subscription.CurrentPeriodEndUtc);
        Assert.False(subscription.IsCurrent(_now.AddDays(8)));
    }

    /// <summary>
    /// Round 3 (Low): an agreement waiting for its first payment could be paused, and Resume then started the paused one,
    /// granting what the plan grants without the payment.
    /// </summary>
    [Fact]
    public async Task PauseAsync_AnIncompleteSubscription_IsRefused()
    {
        // Arrange
        var seed = CreateSubscription();
        seed.Status = SubscriptionStatus.Incomplete;
        var (service, _) = CreateService(seed);

        // Act
        var subscription = await service.PauseAsync("sub-1", "Suspended.", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Incomplete, subscription.Status);
    }

    /// <summary>
    /// Pausing says no payments are taken until the subscription is resumed. One this site bills went back to the period that
    /// had ended during the pause, and every paused period was then billed after all.
    /// </summary>
    [Theory]
    [InlineData("PayLater", false, -40, 0)]
    [InlineData("PayLater", false, 20, 20)]
    [InlineData("PayLater", true, -40, -40)]
    [InlineData("Stripe", false, -40, -40)]
    public async Task ResumeAsync_APausedSubscription_StartsItsNextPeriodNowOnlyWhenItsPeriodEndedAndThisSiteBillsIt(string provider, bool finished, int periodEndDays, int expectedDays)
    {
        // Arrange
        var seed = CreateSubscription();
        seed.ProviderKey = provider;
        seed.Status = SubscriptionStatus.Paused;
        seed.CurrentPeriodStartUtc = _now.AddDays(periodEndDays - 30);
        seed.CurrentPeriodEndUtc = _now.AddDays(periodEndDays);
        seed.NextBillingUtc = null;
        seed.BillingCycleLimit = finished ? 1 : null;
        var (service, _) = CreateService(seed);

        // Act
        var subscription = await service.ResumeAsync("sub-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(_now.AddDays(expectedDays), subscription.CurrentPeriodEndUtc);
        Assert.Equal(_now.AddDays(expectedDays), subscription.NextBillingUtc);
        Assert.Equal(1, subscription.CyclesBilled);
    }

    /// <summary>
    /// A payment that arrives after the grace days brings back an agreement nobody canceled. A report without money, and one
    /// for an agreement somebody left, don't.
    /// </summary>
    [Theory]
    [InlineData(22, false, true)]
    [InlineData(0, false, false)]
    [InlineData(22, true, false)]
    public async Task RecordRenewalAsync_AfterTheGraceDays_BringsBackOnlyWhatWasPaidAndNotCanceled(int amount, bool canceled, bool comesBack)
    {
        // Arrange
        var subscription = CreateSubscription();
        subscription.Status = SubscriptionStatus.Expired;
        subscription.PastDueSinceUtc = _now.AddDays(-8);
        subscription.CurrentPeriodEndUtc = _now.AddDays(-1);
        subscription.CanceledUtc = canceled ? _now.AddDays(-5) : null;
        var (service, _) = CreateService(subscription);

        // Act
        var updated = await service.RecordRenewalAsync("sub-1", _now.AddDays(-8), new SubscriptionRenewalContext { AmountPaid = amount }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(comesBack ? SubscriptionStatus.Active : SubscriptionStatus.Expired, updated.Status);
        Assert.Equal(comesBack ? null : _now.AddDays(-8), updated.PastDueSinceUtc);
        Assert.Equal(comesBack, updated.IsCurrent(_now));
    }

    /// <summary>
    /// Once the provider says an agreement is paid again, the next failure gets grace days of its own.
    /// </summary>
    [Fact]
    public async Task SyncFromProviderAsync_ToActive_EndsTheGraceWindow()
    {
        // Arrange
        var (service, _) = CreateService(CreateSubscription());
        await service.MarkPastDueAsync("sub-1", "The card was declined.", TestContext.Current.CancellationToken);

        // Act
        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext { Status = SubscriptionStatus.Active }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Null(subscription.PastDueSinceUtc);
        Assert.Null(subscription.GraceEndsUtc);
    }

    /// <summary>
    /// A cheaper plan starts with the period after the one that is paid, whoever notices it first.
    /// </summary>
    [Fact]
    public async Task RecordRenewalAsync_PutsTheSubscriptionOnThePlanItChangesTo()
    {
        // Arrange
        var seed = CreateSubscription();
        seed.PlanChange = CreateWaitingChange(seed.CurrentPeriodEndUtc);
        var handler = new RecordingLifecycleHandler();
        var (service, _) = CreateService(seed, handler);

        // Act
        var subscription = await service.RecordRenewalAsync("sub-1", seed.CurrentPeriodEndUtc, new SubscriptionRenewalContext { TransactionId = "in_2", AmountPaid = 50m }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(("Light", 50m, 0m, DurationType.Year), (subscription.Title, subscription.Amount, subscription.TaxAmount, subscription.DurationType));
        Assert.Equal(subscription.CurrentPeriodStartUtc.AddYears(1), subscription.CurrentPeriodEndUtc);
        Assert.Equal("Membership", Assert.Single(handler.Contexts).PlanChanged.PreviousTitle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelAsync_DropsAPlanChangeThatWaits(bool atPeriodEnd)
    {
        var seed = CreateSubscription();
        seed.PlanChange = CreateWaitingChange(seed.CurrentPeriodEndUtc);
        var (service, _) = CreateService(seed);

        var subscription = await service.CancelAsync("sub-1", atPeriodEnd, "The customer canceled.", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal((null, "Membership"), (subscription.PlanChange, subscription.Title));
    }

    /// <summary>
    /// A gateway calls what is left of a paid period a trial when the next period has another length.
    /// </summary>
    [Theory]
    [InlineData(1, SubscriptionStatus.Active)]
    [InlineData(0, SubscriptionStatus.Trialing)]
    public async Task SyncFromProviderAsync_KeepsASubscriptionThatWasPaidActive(int cyclesBilled, SubscriptionStatus expected)
    {
        var seed = CreateSubscription();
        seed.CyclesBilled = cyclesBilled;
        var (service, _) = CreateService(seed);

        var subscription = await service.SyncFromProviderAsync("sub-1", new SubscriptionProviderSyncContext { Status = SubscriptionStatus.Trialing }, TestContext.Current.CancellationToken);

        Assert.Equal(expected, subscription.Status);
    }

    private static SubscriptionPlanChange CreateWaitingChange(DateTime effectiveUtc)
        => new()
        {
            Id = "change-1",
            State = SubscriptionPlanChangeState.Scheduled,
            PlanId = "light",
            Title = "Light",
            Amount = 50m,
            DurationType = DurationType.Year,
            AtPeriodEnd = true,
            EffectiveUtc = effectiveUtc,
            ProrationUtc = _now,
        };

    private static Subscription CreateSubscription()
        => new()
        {
            ItemId = "sub-1",
            Title = "Membership",
            OwnerId = "owner-1",
            ProviderKey = "Stripe",
            ProviderSubscriptionId = "sub_stripe_1",
            Status = SubscriptionStatus.Active,
            Currency = "USD",
            Amount = 20m,
            TaxAmount = 2m,
            BillingDuration = 1,
            DurationType = DurationType.Month,
            CyclesBilled = 1,
            CurrentPeriodStartUtc = _now.AddDays(-10),
            CurrentPeriodEndUtc = _now.AddDays(20),
            NextBillingUtc = _now.AddDays(20),
            CreatedUtc = _now.AddDays(-10),
            UpdatedUtc = _now.AddDays(-10),
        };

    private static (DefaultSubscriptionLifecycleService Service, InMemorySubscriptionStore Store) CreateService(
        Subscription seed,
        ISubscriptionLifecycleHandler handler = null)
    {
        var store = new InMemorySubscriptionStore(seed);

        var manager = new SubscriptionManager(
            store,
            [],
            NullLogger<CatalogManager<Subscription>>.Instance);

        var service = new DefaultSubscriptionLifecycleService(
            manager,
            new LocalLock(NullLogger<LocalLock>.Instance),
            SiteServiceFactory.Create(new SubscriptionSettings { DunningGraceDays = 7 }),
            new TestClock(_now),
            handler is null ? [] : [handler],
            NullLogger<DefaultSubscriptionLifecycleService>.Instance,
            new FakePaymentProviderResolver("PayLater"));

        return (service, store);
    }

    private sealed class RecordingLifecycleHandler : SubscriptionLifecycleHandlerBase
    {
        public List<SubscriptionLifecycleContext> Contexts { get; } = [];

        public override Task ChangedAsync(SubscriptionLifecycleContext context)
        {
            Contexts.Add(context);

            return Task.CompletedTask;
        }
    }
}
