using System.Runtime.InteropServices;
using CrestApps.OrchardCore.Checkout.Core.Telemetry;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Checkout.Jobs;

/// <summary>
/// Periodically reconciles checkout sessions that still have non-terminal payment attempts against the
/// payment providers' authoritative APIs. This is the crash-recovery safety net: if a node crashes, a
/// distributed cache entry is evicted, a customer abandons a redirect, or a webhook is lost, the durable
/// attempt is still swept up here and settled or failed based on what really happened at the gateway, so
/// a real charge is never left unrecorded.
/// </summary>
/// <remarks>
/// Its lock expires after 60 seconds while each session can wait on a provider's API, so the
/// <c>crestapps.background_task.lock.utilization</c> of this job is the signal to watch: near 1, a second node can
/// start the same sweep.
/// </remarks>
public sealed class CheckoutReconciliationJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CheckoutReconciliation";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => CheckoutJobLocks.Expiration;

    /// <inheritdoc/>
    protected override string LockName => CheckoutJobLocks.PaidOrders;

    /// <inheritdoc/>
    protected override bool TakesTurns => true;

    private static readonly TimeSpan _minimumAge = TimeSpan.FromMinutes(2);

    private const int MaxSessionsPerRun = 100;

    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="CheckoutReconciliationJob"/> class.
    /// </summary>
    /// <param name="clock">The clock used to calculate the cutoff time for pending attempts.</param>
    public CheckoutReconciliationJob(IClock clock)
    {
        _clock = clock;
    }

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CheckoutReconciliationJob>("Checkout payment reconciliation");
        job.Description = LocalizationSource.Create<CheckoutReconciliationJob>("Reconciles pending checkout payment attempts against their providers.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var attemptStore = serviceProvider.GetRequiredService<IPaymentAttemptStore>();
        var engine = serviceProvider.GetRequiredService<ICheckoutEngine>();
        var logger = serviceProvider.GetRequiredService<ILogger<CheckoutReconciliationJob>>();

        var sessionStore = serviceProvider.GetRequiredService<ICheckoutSessionStore>();
        var siteService = serviceProvider.GetRequiredService<ISiteService>();

        var now = _clock.UtcNow;
        var olderThanUtc = now - _minimumAge;
        var pending = (await attemptStore.GetPendingAsync(olderThanUtc, cancellationToken)).ToList();

        // A checkout whose payment was confirmed but whose fulfillment failed has no pending attempt to be
        // found by, so it is found by its own status instead. Without this, a customer who paid moments
        // before a database hiccup would have a confirmed charge and nothing delivered, forever.
        var stuck = await sessionStore.GetStaleAsync(CheckoutSessionStatus.PaymentPending, olderThanUtc, MaxSessionsPerRun, cancellationToken);

        var sessionIds = pending
            .Select(attempt => attempt.SessionId)
            .Concat(stuck.Select(session => session.SessionId))
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // What is waiting is measured from what the sweep already read, never with a query of its own.
        var oldestUtc = pending
            .Select(attempt => attempt.CreatedUtc)
            .Concat(stuck.Select(session => session.CreatedUtc))
            .DefaultIfEmpty(now)
            .Min();

        CheckoutTelemetry.RecordPending(sessionIds.Count, now - oldestUtc);

        var settings = await siteService.GetSettingsAsync<CheckoutSettings>();
        var expiresBefore = now - TimeSpan.FromHours(Math.Max(1, settings.SessionLifetimeHours));

        // Checkouts whose customer opened a payment, left it unfinished and hasn't come back to it for a checkout's lifetime.
        // Nothing of them is in flight, so nobody is waiting for the provider either.
        var abandoned = pending
            .GroupBy(attempt => attempt.SessionId, StringComparer.Ordinal)
            .Where(attempts => !string.IsNullOrEmpty(attempts.Key) && attempts.All(attempt => !attempt.IsInFlight() && (attempt.AskedUtc ?? attempt.UpdatedUtc) < expiresBefore))
            .Select(attempts => attempts.Key)
            .ToHashSet(StringComparer.Ordinal);

        var completed = 0;
        var failed = 0;
        var expired = 0;

        // It completes the checkout through the engine, then lets a scheduled charge that waited for the payment go on and
        // has a person look at a payment whose outcome stays unknown.
        var resolution = serviceProvider.GetService<IPaymentResolutionService>();

        // Each asks a payment provider, which can be slow. The run stops before other jobs could take the lock. The order
        // changes with each run, so the ones that stay pending don't keep the others from being looked at.
        var deadline = now + (LockExpiration * 0.6);
        Random.Shared.Shuffle(CollectionsMarshal.AsSpan(sessionIds));

        foreach (var sessionId in sessionIds)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (_clock.UtcNow > deadline)
            {
                run.BudgetExceeded();

                break;
            }

            using var logScope = logger.BeginScope(new Dictionary<string, object> { ["CheckoutSessionId"] = sessionId });

            try
            {
                // Completing rather than merely reconciling is what makes this a recovery path instead of a
                // bookkeeping job. A customer who paid and then closed the browser has a settled charge and an
                // unfulfilled purchase; verifying the attempt without running completion would leave it that
                // way forever. The engine is idempotent, so a session the customer finished in the meantime is
                // reported as already completed and nothing runs twice.
                var result = resolution is null
                    ? await engine.TryCompleteAsync(sessionId, cancellationToken)
                    : await resolution.CheckAsync(sessionId, cancellationToken);

                run.AddItems(1, CheckoutTelemetry.GetResult(result.Status));

                // Asked a moment ago, the provider still has no payment. It is closed at the provider before the checkout is,
                // so an old pay page can't take money for it later.
                if (result.Status == CheckoutCompletionStatus.Pending &&
                    abandoned.Contains(sessionId) &&
                    (await engine.ExpireAsync(sessionId, cancellationToken)) is { Status: CheckoutCompletionStatus.Canceled } ended &&
                    string.IsNullOrEmpty(ended.ErrorMessage))
                {
                    expired++;
                    run.AddItems(1, "expired");
                }

                if (result.Status == CheckoutCompletionStatus.Completed)
                {
                    completed++;

                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation("Checkout session '{SessionId}' was completed by the reconciliation sweep after the customer left the payment flow.", sessionId);
                    }
                }
            }
            catch (Exception exception)
            {
                failed++;
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                logger.LogError(exception, "Failed to reconcile checkout session '{SessionId}' during the background sweep.", sessionId);
                run.ReportError(exception);
            }
        }

        if (resolution is not null)
        {
            run.AddItems(await resolution.PostWaitingReturnsAsync(cancellationToken), "returns_posted");
        }

        expired += await ExpireAbandonedAsync(sessionStore, expiresBefore, deadline, engine, logger, run, cancellationToken);

        if (sessionIds.Count > 0 || expired > 0)
        {
            CheckoutLog.ReconciliationSwept(logger, sessionIds.Count, completed, failed, expired, (now - oldestUtc).TotalSeconds);
        }
    }

    // A checkout nobody finished still holds whatever the provider set aside for it: an authorization, a
    // pending intent, a subscription waiting on confirmation. Releasing those after the configured lifetime
    // is what keeps the provider's side from filling with the site's forgotten checkouts. The engine refuses
    // to expire anything that actually collected money, so this can never close a paid purchase.
    private async Task<int> ExpireAbandonedAsync(
        ICheckoutSessionStore sessionStore,
        DateTime before,
        DateTime deadline,
        ICheckoutEngine engine,
        ILogger logger,
        MeasuredTaskRun run,
        CancellationToken cancellationToken)
    {
        var expired = 0;

        // A checkout left waiting on its payment, such as a card whose 3-D Secure was abandoned, is expired too: its open
        // payment would otherwise hold what it pays for, a pay link's transaction included, for good. The engine leaves
        // one alone while any payment succeeded or the provider won't cancel it.
        foreach (var status in new[] { CheckoutSessionStatus.Pending, CheckoutSessionStatus.AwaitingProvider, CheckoutSessionStatus.PaymentPending })
        {
            var stale = await sessionStore.GetStaleAsync(status, before, MaxSessionsPerRun, cancellationToken);

            foreach (var session in stale)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return expired;
                }

                if (_clock.UtcNow > deadline)
                {
                    run.BudgetExceeded();

                    return expired;
                }

                try
                {
                    var result = await engine.ExpireAsync(session.SessionId, cancellationToken);

                    // A checkout that had already ended comes back canceled with a message; only one this call
                    // expired counts.
                    if (result.Status == CheckoutCompletionStatus.Canceled && string.IsNullOrEmpty(result.ErrorMessage))
                    {
                        expired++;
                        run.AddItems(1, "expired");
                    }
                }
                catch (Exception exception)
                {
                    run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                    logger.LogError(exception, "Failed to expire abandoned checkout session '{SessionId}'.", session.SessionId);
                    run.ReportError(exception);
                }
            }
        }

        return expired;
    }
}
