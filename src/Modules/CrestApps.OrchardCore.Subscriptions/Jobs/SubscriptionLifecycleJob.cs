using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Jobs;

/// <summary>
/// Moves subscriptions forward on time rather than only when someone happens to look at them.
/// </summary>
/// <remarks>
/// Two things go wrong without this sweep. An agreement whose renewal payment failed stays past due
/// forever, so a customer who never paid keeps their access indefinitely. And an agreement that reached the
/// number of cycles the customer agreed to keeps a next-billing date, so it looks due to bill something it
/// must not.
///
/// The sweep deliberately does not charge anyone. A gateway-backed agreement is billed by the gateway, and
/// an offline one is invoiced by its own provider's renewal path. What happens here is only the passage of
/// time being applied to state.
/// </remarks>
public sealed class SubscriptionLifecycleJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SubscriptionLifecycle";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => CheckoutJobLocks.Expiration;

    /// <inheritdoc/>
    protected override string LockName => CheckoutJobLocks.PaidOrders;

    /// <inheritdoc/>
    protected override bool TakesTurns => true;

    private const int LapsedPageSize = 100;

    // Enough for one run to stay within its lock; what is left is expired by the next run.
    private const int MaxLapsedPages = 10;

    // The sweep runs every half hour, so a canceled or finished subscription is found within the hour its paid period ends.
    // One whose period ended long before is the backlog recorded before the sweep looked for them.
    private static readonly TimeSpan _backlogAge = TimeSpan.FromDays(7);

    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionLifecycleJob"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public SubscriptionLifecycleJob(ILogger<SubscriptionLifecycleJob> logger)
        => _logger = logger;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SubscriptionLifecycleJob>("Subscription lifecycle");
        job.Description = LocalizationSource.Create<SubscriptionLifecycleJob>("Expires subscriptions whose dunning grace period elapsed and closes agreements that reached their agreed number of cycles.");
        job.Schedule = "*/30 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var subscriptionManager = serviceProvider.GetRequiredService<ISubscriptionManager>();
        var lifecycleService = serviceProvider.GetRequiredService<ISubscriptionLifecycleService>();
        var providerResolver = serviceProvider.GetRequiredService<ICheckoutPaymentProviderResolver>();
        var clock = serviceProvider.GetRequiredService<IClock>();

        var now = clock.UtcNow;

        // It stops before other jobs could take the lock. The next run goes on with the agreements that are left.
        var deadline = now + (LockExpiration * 0.6);

        await ExpireLapsedAsync(subscriptionManager, lifecycleService, clock, run, now, deadline, cancellationToken);
        await RenewDueAsync(subscriptionManager, lifecycleService, providerResolver, clock, run, now, deadline, cancellationToken);
    }

    // A past-due agreement whose grace window ran out is over, and so is a canceled one, or a fixed term that billed its last
    // cycle, whose paid period ended. Leaving any of them as it is would give away the plan: nothing else revokes what it
    // granted, such as a sold site.
    private async Task ExpireLapsedAsync(
        ISubscriptionManager subscriptionManager,
        ISubscriptionLifecycleService lifecycleService,
        IClock clock,
        MeasuredTaskRun run,
        DateTime now,
        DateTime deadline,
        CancellationToken cancellationToken)
    {
        // An expired agreement leaves the query, so each page starts after the ones that could not be expired.
        var stuck = 0;

        for (var page = 0; page < MaxLapsedPages; page++)
        {
            var lapsed = await subscriptionManager.GetLapsedAsync(now, stuck, LapsedPageSize, cancellationToken);

            foreach (var subscription in lapsed)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                if (clock.UtcNow > deadline)
                {
                    run.BudgetExceeded();

                    return;
                }

                // Nothing left to bill is not always the end: a gateway that took back a cancellation hasn't said yet when
                // it bills next.
                if (subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing &&
                    !subscription.CancelAtPeriodEnd &&
                    !ReachedCycleLimit(subscription))
                {
                    stuck++;

                    continue;
                }

                if (!await TryExpireAsync(lifecycleService, subscription, run, now, cancellationToken))
                {
                    stuck++;
                    run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);

                    continue;
                }

                run.AddItems(1, "expired");
            }

            if (lapsed.Count < LapsedPageSize)
            {
                return;
            }
        }
    }

    private async Task<bool> TryExpireAsync(ISubscriptionLifecycleService lifecycleService, Subscription subscription, MeasuredTaskRun run, DateTime now, CancellationToken cancellationToken)
    {
        var isPastDue = subscription.Status == SubscriptionStatus.PastDue;
        var reason = subscription.Status switch
        {
            SubscriptionStatus.PastDue => "The grace period for the unpaid renewal elapsed.",
            SubscriptionStatus.Canceled => "The subscription was canceled and the period it was paid for ended.",
            _ => GetEndReason(ReachedCycleLimit(subscription)),
        };

        try
        {
            // A store with an "expired" e-mail workflow would otherwise mail everyone who ever canceled or finished a fixed
            // term, the first time the sweep runs after the upgrade.
            await lifecycleService.ExpireAsync(
                subscription.ItemId,
                reason,
                !isPastDue && subscription.CurrentPeriodEndUtc < now - _backlogAge ? SubscriptionConstants.LapsedBacklogSource : null,
                cancellationToken);

            return true;
        }
        catch (Exception exception)
        {
            // One bad agreement must not stop the sweep; it stays lapsed and is retried next run.
            _logger.LogError(exception, "Failed to expire lapsed subscription '{SubscriptionId}'.", subscription.ItemId);
            run.ReportError(exception);

            return false;
        }
    }

    // Whether every cycle the agreement was sold for was billed.
    private static bool ReachedCycleLimit(Subscription subscription)
        => subscription.BillingCycleLimit.HasValue && subscription.CyclesBilled >= subscription.BillingCycleLimit.Value;

    private static string GetEndReason(bool reachedLimit)
        => reachedLimit
            ? "The subscription reached the number of billing cycles it was sold for."
            : "The subscription was set to end at the close of the paid period.";

    // Walks every agreement whose next billing date has passed and does what its provider cannot.
    private async Task RenewDueAsync(
        ISubscriptionManager subscriptionManager,
        ISubscriptionLifecycleService lifecycleService,
        ICheckoutPaymentProviderResolver providerResolver,
        IClock clock,
        MeasuredTaskRun run,
        DateTime now,
        DateTime deadline,
        CancellationToken cancellationToken)
    {
        var due = await subscriptionManager.GetDueForRenewalAsync(now, cancellationToken);

        foreach (var subscription in due)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (clock.UtcNow > deadline)
            {
                run.BudgetExceeded();

                return;
            }

            var reachedLimit = ReachedCycleLimit(subscription);

            try
            {
                if (reachedLimit || subscription.CancelAtPeriodEnd)
                {
                    // An agreement that has billed every cycle the customer agreed to is finished, even
                    // though its period has not run out yet. Closing it stops it from appearing as an open
                    // commitment forever.
                    await lifecycleService.ExpireAsync(
                        subscription.ItemId,
                        GetEndReason(reachedLimit),
                        cancellationToken);

                    run.AddItems(1, "expired");

                    continue;
                }

                var provider = providerResolver.GetProvider(subscription.ProviderKey);

                if (provider is not null && CheckoutPaymentMethodSelector.IsGateway(provider))
                {
                    // A gateway owns this schedule and reports each cycle through its webhook. Advancing it
                    // here would claim a payment the gateway has not confirmed.
                    run.AddItems(1, "skipped");

                    continue;
                }

                // Nobody else will move an offline agreement: the provider records the next cycle's debt, and
                // this is what records that the cycle began. Without it the agreement would sit at its first
                // period forever while the customer kept being invoiced.
                await lifecycleService.RecordRenewalAsync(
                    subscription.ItemId,
                    subscription.NextBillingUtc ?? subscription.CurrentPeriodEndUtc,
                    new SubscriptionRenewalContext { AmountPaid = null },
                    cancellationToken);

                run.AddItems(1, "renewed");
            }
            catch (Exception exception)
            {
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                _logger.LogError(exception, "Failed to advance due subscription '{SubscriptionId}'.", subscription.ItemId);
                run.ReportError(exception);
            }
        }
    }
}
