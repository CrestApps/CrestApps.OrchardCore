using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PayLater.Services;

/// <summary>
/// Creates the next billing cycle for recurring Pay Later commitments once the period they cover has ended.
/// </summary>
/// <remarks>
/// A gateway keeps the schedule for a card subscription and simply charges again. Pay Later has no gateway,
/// so if nothing advances the schedule a recurring commitment bills exactly once and then quietly stops —
/// the customer keeps what they subscribed to and the site owner never invoices for it again. This sweep is
/// that missing clock.
///
/// It is deliberately conservative: it never touches money, only records the next period's debt, and it
/// marks the cycle it came from as spawned before committing, so a retry or a second node cannot invoice the
/// same period twice.
/// </remarks>
public sealed class PayLaterRenewalJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "PayLaterRenewal";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

    // A cycle is only created once the period has genuinely ended. Without a small grace the sweep and the
    // clock can disagree by milliseconds at the boundary and invoice a period a moment early.
    private static readonly TimeSpan _grace = TimeSpan.FromMinutes(1);

    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayLaterRenewalJob"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public PayLaterRenewalJob(ILogger<PayLaterRenewalJob> logger)
        => _logger = logger;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<PayLaterRenewalJob>("Pay Later renewals");
        job.Description = LocalizationSource.Create<PayLaterRenewalJob>("Creates the next outstanding balance for recurring Pay Later commitments whose billing period has ended.");
        job.Schedule = "*/30 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var transactionManager = serviceProvider.GetRequiredService<ITransactionManager>();
        var filters = serviceProvider.GetServices<ITransactionRenewalFilter>();
        var siteService = serviceProvider.GetRequiredService<ISiteService>();
        var distributedLock = serviceProvider.GetRequiredService<IDistributedLock>();
        var localizer = serviceProvider.GetRequiredService<IStringLocalizer<PayLaterRenewalJob>>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var localClock = serviceProvider.GetRequiredService<ILocalClock>();

        var now = clock.UtcNow;
        var due = await transactionManager.GetDueForRenewalAsync(now - _grace, cancellationToken);

        if (due.Count == 0)
        {
            run.Skip();

            return;
        }

        // Each cycle falls due under the payer's terms, as the first one did.
        var dueDates = new PayLaterDueDateResolver(siteService, serviceProvider);

        foreach (var transaction in due)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (!string.Equals(transaction.Source, PayLaterCheckoutPaymentProvider.ProcessorKey, StringComparison.OrdinalIgnoreCase))
            {
                // Another provider owns this agreement's schedule; only its own renewal path may advance it.
                continue;
            }

            try
            {
                run.AddItems(1, await RenewAsync(transactionManager, filters, distributedLock, localizer, localClock, dueDates, transaction, now, cancellationToken)
                    ? "renewed"
                    : "skipped");
            }
            catch (Exception exception)
            {
                // One bad agreement must not stop the rest of the sweep. The cycle stays unspawned, so the
                // next run tries it again.
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                _logger.LogError(exception, "Failed to create the next Pay Later billing cycle for transaction '{TransactionId}'.", transaction.ItemId);
                run.ReportError(exception);
            }
        }
    }

    // Returns whether the next cycle was created.
    private static async Task<bool> RenewAsync(
        ITransactionManager transactionManager,
        IEnumerable<ITransactionRenewalFilter> filters,
        IDistributedLock distributedLock,
        IStringLocalizer localizer,
        ILocalClock localClock,
        PayLaterDueDateResolver dueDates,
        Transaction transaction,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var recurrence = transaction.Recurrence;

        if (recurrence?.GetNextCycleUtc() is null)
        {
            return false;
        }

        // Two nodes running the sweep at the same moment would otherwise both see an unspawned cycle and
        // each create the next period's debt.
        var (locker, locked) = await distributedLock.TryAcquireLockAsync(
            "PAY_LATER_RENEWAL_" + transaction.ItemId,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(2));

        if (!locked)
        {
            return false;
        }

        await using var _ = locker;

        // Re-read inside the lock: the holder of the lock may have just spawned this very cycle.
        var current = await transactionManager.FindByIdAsync(transaction.ItemId, cancellationToken);

        if (current?.Recurrence?.GetNextCycleUtc() is null)
        {
            return false;
        }

        if (!await MayRenewAsync(transactionManager, filters, localizer, current, now, cancellationToken))
        {
            return false;
        }

        var next = await BuildNextCycleAsync(transactionManager, localizer, localClock, dueDates, current, now, cancellationToken);

        // The source is marked before the new cycle is created so a crash between the two leaves the
        // schedule stopped rather than invoicing the same period on every later sweep.
        current.Recurrence.NextCycleCreated = true;

        current.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.Note,
            Message = localizer["The next billing cycle was invoiced as transaction '{0}'.", next.ItemId].Value,
        });

        await transactionManager.UpdateAsync(current, cancellationToken: cancellationToken);
        await transactionManager.CreateAsync(next, cancellationToken: cancellationToken);

        return true;
    }

    // The agreement may live in another module, such as a subscription still waiting for its first payment, or one that was
    // canceled; invoicing it regardless billed what the customer no longer owed. Any filter that stops it stops the
    // schedule for good; otherwise any that holds it leaves the cycle for a later sweep.
    private static async Task<bool> MayRenewAsync(
        ITransactionManager transactionManager,
        IEnumerable<ITransactionRenewalFilter> filters,
        IStringLocalizer localizer,
        Transaction current,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var decision = TransactionRenewalDecision.Renew;

        foreach (var filter in filters)
        {
            var answer = await filter.DecideAsync(current, cancellationToken);

            if (answer > decision)
            {
                decision = answer;
            }
        }

        if (decision == TransactionRenewalDecision.Stop)
        {
            current.Recurrence.Canceled = true;
            current.Events.Add(new TransactionEvent
            {
                CreatedUtc = now,
                Type = TransactionEventType.Note,
                Message = localizer["The agreement this balance belongs to has ended, so no further billing period is invoiced."].Value,
            });

            await transactionManager.UpdateAsync(current, cancellationToken: cancellationToken);
        }

        return decision == TransactionRenewalDecision.Renew;
    }

    private static async Task<Transaction> BuildNextCycleAsync(
        ITransactionManager transactionManager,
        IStringLocalizer localizer,
        ILocalClock localClock,
        PayLaterDueDateResolver dueDates,
        Transaction source,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var recurrence = source.Recurrence;
        var periodStart = recurrence.NextPeriodStartUtc ?? recurrence.PeriodEndUtc;

        var next = await transactionManager.NewAsync(cancellationToken: cancellationToken);

        next.Title = source.Title;
        next.Source = source.Source;
        next.OwnerId = source.OwnerId;
        next.OwnerKind = source.OwnerKind;
        next.GuestContactName = source.GuestContactName;
        next.GuestContactEmail = source.GuestContactEmail;
        next.ReferenceType = source.ReferenceType;
        next.ReferenceId = source.ReferenceId;
        next.ReferenceVersionId = source.ReferenceVersionId;
        next.CheckoutSessionId = source.CheckoutSessionId;

        // The same party owes every cycle, so its invoice and reminders go to whoever owed the first.
        next.PayerKind = source.PayerKind;
        next.PayerId = source.PayerId;
        next.PayerContact = source.PayerContact;
        next.ParentReferenceType = source.ParentReferenceType;
        next.ParentReferenceId = source.ParentReferenceId;

        // Each cycle needs its own obligation id: the checkout's per-obligation uniqueness check would
        // otherwise treat the new period as a duplicate of the first one and skip it.
        next.ObligationId = $"{source.ObligationId}:cycle-{recurrence.CycleNumber + 1}";
        next.Currency = source.Currency;

        // The next period bills what the agreement agreed to, which is the same amount as the cycle it
        // follows. Tax is carried forward rather than recomputed: re-rating a settled agreement with
        // today's rules would silently change what the customer signed up for.
        // Priced from the agreement's cycle amount rather than the previous debt: the first cycle may have
        // carried a one-off discount, and copying it forward would grant that discount on every cycle.
        next.Amount = recurrence.CycleAmount;
        next.TaxAmount = recurrence.CycleTaxAmount;
        next.TotalAmount = next.Amount + next.TaxAmount;
        next.AmountPaid = 0m;
        next.Status = TransactionStatus.Outstanding;
        next.CreatedUtc = now;
        next.UpdatedUtc = now;
        // A renewal always has a due date, or it never becomes overdue and the agreement never lapses. With no payment
        // term and no number of days it is due on the first day of the period it bills.
        next.DueUtc = await dueDates.GetDueUtcAsync(periodStart, source.GetPayer(), cancellationToken) ?? periodStart;

        next.Recurrence = new TransactionRecurrence
        {
            BillingDuration = recurrence.BillingDuration,
            DurationType = recurrence.DurationType,
            PeriodStartUtc = periodStart,
            PeriodEndUtc = recurrence.Advance(periodStart),
            CycleNumber = recurrence.CycleNumber + 1,
            CycleLimit = recurrence.CycleLimit,
            CycleAmount = recurrence.CycleAmount,
            CycleTaxAmount = recurrence.CycleTaxAmount,
        };

        // The period's first day as the site reads it, in its own time zone.
        var localPeriodStart = (await localClock.ConvertToLocalAsync(DateTime.SpecifyKind(periodStart, DateTimeKind.Utc))).DateTime;

        next.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.Created,
            Message = localizer["An outstanding Pay later balance was recorded for the billing period starting {0:d}.", localPeriodStart].Value,
        });

        return next;
    }
}
