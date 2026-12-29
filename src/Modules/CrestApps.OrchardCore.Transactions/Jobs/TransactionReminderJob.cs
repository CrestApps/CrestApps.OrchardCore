using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Transactions.Jobs;

/// <summary>
/// Sweeps outstanding transactions and sends payment reminders on the cadence
/// configured in <see cref="TransactionReminderSettings"/>. It also raises
/// <see cref="ITransactionEventHandler.BecameOverdueAsync"/>, once per transaction, for each one it finds unpaid after
/// the day it was due.
/// </summary>
public sealed class TransactionReminderJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TransactionReminder";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TransactionReminderJob>("Transaction payment reminders");
        job.Description = LocalizationSource.Create<TransactionReminderJob>("Sends reminders for outstanding transactions on the configured cadence.");
        job.Schedule = "0 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var siteService = serviceProvider.GetRequiredService<ISiteService>();
        var settings = await siteService.GetSettingsAsync<TransactionReminderSettings>();

        var clock = serviceProvider.GetRequiredService<IClock>();
        var manager = serviceProvider.GetRequiredService<ITransactionManager>();
        var logger = serviceProvider.GetRequiredService<ILogger<TransactionReminderJob>>();

        // Entries a stopped process left waiting for their customer credit change are completed first, so nothing stays
        // half done; each completes under its transaction's lock and records a payment issue when it can't.
        // They are saved before the sweep goes on, which saves each transaction in a session of its own.
        await ScopedWork.RunAsync(serviceProvider, async services =>
            run.AddItems(await ReconcileCreditAsync(services, logger, cancellationToken), "credit_reconciled"));

        var utcNow = clock.UtcNow;

        // Money may be on its way for these: a bank takes days to settle a debit. Until it clears or fails they are
        // neither overdue nor chased. Read once for the sweep.
        var inFlight = serviceProvider.GetService<IPaymentsInFlight>() is { } paymentsInFlight
            ? await paymentsInFlight.ListAsync(cancellationToken)
            : new Dictionary<string, PaymentAttempt>();

        Transaction[] candidates = [.. (await manager.GetOutstandingDueAsync(utcNow, cancellationToken)).Where(transaction => !inFlight.ContainsKey(transaction.ItemId))];

        // Overdue is reported even when scheduled reminders are turned off: a module that keeps its own state in step
        // with a transaction needs to know, whether or not the owner is chased for it.
        run.AddItems(await RaiseOverdueAsync(serviceProvider, candidates, utcNow, run, logger, cancellationToken), "became_overdue");

        if (!settings.Enabled)
        {
            return;
        }

        // Reminders go out in the site's daytime only; the sweep runs every hour, so the next one in the hours sends them.
        if (serviceProvider.GetService<ILocalClock>() is { } localClock &&
            !settings.IsSendingHour((await localClock.GetLocalNowAsync()).Hour))
        {
            return;
        }

        // The parties kept out of reminders, read once for the sweep.
        var exclusions = serviceProvider.GetService<IPartyCollectionSettingsService>() is { } partySettings
            ? await partySettings.GetExclusionsAsync(cancellationToken)
            : new PartyCollectionExclusions([]);

        if (TransactionReminderSchedule.IsStaged(settings))
        {
            await SendStagedAsync(serviceProvider, manager, exclusions, [.. candidates.Where(transaction => !exclusions.AreRemindersPaused(transaction))], inFlight, settings, utcNow, run, logger, cancellationToken);

            return;
        }

        foreach (var transaction in candidates)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                if (await SendAsync(serviceProvider, transaction, IsOwedReminderDue, static (service, current, token) => service.SendReminderAsync(current, token), cancellationToken))
                {
                    run.AddItems(1, "reminded");
                }
            }
            catch (Exception ex)
            {
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                logger.LogError(ex, "Failed to send a payment reminder for transaction '{TransactionId}'.", transaction.ItemId);
                run.ReportError(ex);
            }
        }

        if (settings.UpcomingReminderDays <= 0)
        {
            return;
        }

        var comingDue = await manager.GetComingDueAsync(utcNow, utcNow.AddDays(settings.UpcomingReminderDays), cancellationToken);

        foreach (var transaction in comingDue)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                if (await SendAsync(serviceProvider, transaction, IsComingDueReminderDue, static (service, current, token) => service.SendUpcomingReminderAsync(current, token), cancellationToken))
                {
                    run.AddItems(1, "reminded_upcoming");
                }
            }
            catch (Exception ex)
            {
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                logger.LogError(ex, "Failed to send an upcoming payment reminder for transaction '{TransactionId}'.", transaction.ItemId);
                run.ReportError(ex);
            }
        }

        // A transaction charged to a saved payment method is not chased while the charge and its retries are pending.
        bool IsOwedReminderDue(Transaction transaction)
            => !transaction.RemindersPaused && !exclusions.AreRemindersPaused(transaction) && transaction.AutoCharge is null && IsReminderDue(transaction, settings, utcNow);

        bool IsComingDueReminderDue(Transaction transaction)
            => !transaction.RemindersPaused && !exclusions.AreRemindersPaused(transaction) && !inFlight.ContainsKey(transaction.ItemId) && IsUpcomingReminderDue(transaction, settings, utcNow);
    }

    // The staged policy: each transaction gets the latest step whose day has come, once. A step before the due date says
    // it is coming due (and names what it will be charged to); the others say it is owed, except while a charge of a
    // saved payment method is pending.
    private static async Task SendStagedAsync(
        IServiceProvider serviceProvider,
        ITransactionManager manager,
        PartyCollectionExclusions exclusions,
        IReadOnlyList<Transaction> overdue,
        IReadOnlyDictionary<string, PaymentAttempt> inFlight,
        TransactionReminderSettings settings,
        DateTime utcNow,
        MeasuredTaskRun run,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var steps = TransactionReminderSchedule.GetSteps(settings);
        var lead = TransactionReminderSchedule.GetLeadDays(settings);
        var candidates = overdue.ToList();

        if (lead > 0)
        {
            var seen = candidates.Select(transaction => transaction.ItemId).ToHashSet(StringComparer.Ordinal);

            candidates.AddRange((await manager.GetComingDueAsync(utcNow, utcNow.Date.AddDays(lead + 1), cancellationToken))
                .Where(transaction => !inFlight.ContainsKey(transaction.ItemId) && seen.Add(transaction.ItemId)));
        }

        foreach (var transaction in candidates)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (TransactionReminderSchedule.GetDueStep(transaction, settings, utcNow) is not int step)
            {
                continue;
            }

            var before = steps[step] < 0;

            if (!before && transaction.AutoCharge is not null)
            {
                continue;
            }

            try
            {
                var sent = await SendAsync(
                    serviceProvider,
                    transaction,
                    current => !exclusions.AreRemindersPaused(current) &&
                        (before || current.AutoCharge is null) &&
                        TransactionReminderSchedule.GetDueStep(current, settings, utcNow) == step,
                    async (service, current, token) =>
                    {
                        if (!(before
                            ? await service.SendUpcomingReminderAsync(current, token)
                            : await service.SendReminderAsync(current, token)))
                        {
                            return false;
                        }

                        current.ReminderStepsSent = step + 1;

                        return true;
                    },
                    cancellationToken);

                if (sent)
                {
                    run.AddItems(1, before ? "reminded_upcoming" : "reminded");
                }
            }
            catch (Exception ex)
            {
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                logger.LogError(ex, "Failed to send a staged payment reminder for transaction '{TransactionId}'.", transaction.ItemId);
                run.ReportError(ex);
            }
        }
    }

    // Sends one reminder and saves that it went out, in a session of its own, before the next one is sent. The transaction
    // is read again right before: one paid, paused or closed since the sweep listed it, or with a payment being taken
    // right now, gets no reminder.
    private static async Task<bool> SendAsync(
        IServiceProvider serviceProvider,
        Transaction listed,
        Func<Transaction, bool> isDue,
        Func<ITransactionReminderService, Transaction, CancellationToken, Task<bool>> send,
        CancellationToken cancellationToken)
    {
        if (!isDue(listed))
        {
            return false;
        }

        Transaction reminded = null;

        try
        {
            await ScopedWork.RunAsync(serviceProvider, async services =>
            {
                var manager = services.GetRequiredService<ITransactionManager>();
                var current = await manager.FindByIdAsync(listed.ItemId, cancellationToken);

                if (current is null ||
                    !isDue(current) ||
                    !await IsStillOwedAsync(services, current, cancellationToken) ||
                    !await send(services.GetRequiredService<ITransactionReminderService>(), current, cancellationToken))
                {
                    return;
                }

                // It is on its way, so stopping the run no longer keeps it from being recorded.
                reminded = current;
                await manager.UpdateAsync(current, data: null, CancellationToken.None);
            });
        }
        catch (ConcurrencyException) when (reminded is not null)
        {
            // Another job or a person saved the transaction while the reminder was sent. What it changed is kept, and the
            // reminder is recorded on top of it: without that, the next sweep would send it again.
            await ScopedWork.RunUntilSavedAsync(serviceProvider, async services =>
            {
                var manager = services.GetRequiredService<ITransactionManager>();

                if (await manager.FindByIdAsync(reminded.ItemId, CancellationToken.None) is { } current)
                {
                    RecordReminder(reminded, current);
                    await manager.UpdateAsync(current, data: null, CancellationToken.None);
                }
            });
        }

        return reminded is not null;
    }

    // Copies what sending a reminder records.
    private static void RecordReminder(Transaction reminded, Transaction current)
    {
        current.ReminderCount = Math.Max(current.ReminderCount, reminded.ReminderCount);
        current.ReminderStepsSent = Math.Max(current.ReminderStepsSent, reminded.ReminderStepsSent);
        current.LastReminderSentUtc = reminded.LastReminderSentUtc ?? current.LastReminderSentUtc;
        current.UpcomingReminderSentUtc ??= reminded.UpcomingReminderSentUtc;

        // The number the payer was told.
        if (string.IsNullOrEmpty(current.InvoiceNumber))
        {
            current.InvoiceNumber = reminded.InvoiceNumber;
        }

        if (reminded.Events.LastOrDefault(entry => entry.Type == TransactionEventType.ReminderSent) is { } sent &&
            !current.Events.Any(entry => entry.Type == sent.Type && entry.CreatedUtc == sent.CreatedUtc))
        {
            current.Events.Add(sent);
        }
    }

    private static async Task<bool> IsStillOwedAsync(IServiceProvider services, Transaction current, CancellationToken cancellationToken)
    {
        if (current.OutstandingAmount <= 0m || current.RemindersPaused || !TransactionStateMachine.IsCollectable(current.Status))
        {
            return false;
        }

        if (services.GetService<ICheckoutSessionStore>() is { } sessions)
        {
            var checkout = await sessions.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, current.ItemId, cancellationToken: cancellationToken);

            if (checkout?.Status is CheckoutSessionStatus.AwaitingProvider or CheckoutSessionStatus.PaymentPending)
            {
                return false;
            }
        }

        return true;
    }

    // Completes the customer credit changes left waiting, a page of transactions per sweep.
    internal static async Task<int> ReconcileCreditAsync(IServiceProvider serviceProvider, ILogger logger, CancellationToken cancellationToken)
    {
        if (serviceProvider.GetService<ISession>() is not { } session)
        {
            return 0;
        }

        var commands = serviceProvider.GetRequiredService<ITransactionCommandService>();
        var count = 0;

        foreach (var transactionId in await TransactionCreditSettlement.GetPendingAsync(session, 100, cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var result = await commands.ReconcileCreditAsync(transactionId, cancellationToken);

            foreach (var warning in result.Warnings)
            {
                logger.LogWarning("Transaction '{TransactionId}': {Warning}", transactionId, warning);
            }

            count++;
        }

        return count;
    }

    // Marks each transaction that has just become overdue and raises the event, in a session of its own that saves the mark
    // together with what the handlers changed: a save that fails keeps neither, and the next sweep tries again. Returns how
    // many became overdue.
    internal static async Task<int> RaiseOverdueAsync(
        IServiceProvider serviceProvider,
        IEnumerable<Transaction> candidates,
        DateTime utcNow,
        MeasuredTaskRun run,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var overdue = 0;

        foreach (var candidate in candidates)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (!IsNewlyOverdue(candidate, utcNow))
            {
                continue;
            }

            var marked = false;

            try
            {
                await ScopedWork.RunAsync(serviceProvider, async services =>
                {
                    var manager = services.GetRequiredService<ITransactionManager>();
                    var transaction = await manager.FindByIdAsync(candidate.ItemId, cancellationToken);

                    marked = transaction is not null && IsNewlyOverdue(transaction, utcNow);

                    if (marked)
                    {
                        transaction.BecameOverdueUtc = utcNow;
                        await manager.UpdateAsync(transaction, data: null, cancellationToken);
                        await services.GetServices<ITransactionEventHandler>().BecameOverdueAsync(transaction, logger, cancellationToken);
                    }
                });

                if (marked)
                {
                    overdue++;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to report that transaction '{TransactionId}' became overdue.", candidate.ItemId);
                run.ReportError(ex);
            }
        }

        return overdue;
    }

    // Overdue once the day it was due has passed with money still owed, the same way a payment due today is not
    // behind yet. A transaction without a due date never becomes overdue.
    internal static bool IsNewlyOverdue(Transaction transaction, DateTime utcNow)
        => transaction.BecameOverdueUtc is null &&
            TransactionStateMachine.IsCollectable(transaction.Status) &&
            transaction.OutstandingAmount > 0m &&
            transaction.DueUtc is DateTime dueUtc &&
            dueUtc.Date < utcNow.Date;

    // One notice per payment, inside the window before it falls due. A payment created already inside the
    // window (a plan whose next payment is two days away) still gets it, because the window is measured from now.
    internal static bool IsUpcomingReminderDue(Transaction transaction, TransactionReminderSettings settings, DateTime utcNow)
        => settings.UpcomingReminderDays > 0 &&
            transaction.UpcomingReminderSentUtc is null &&
            transaction.OutstandingAmount > 0m &&
            transaction.DueUtc is DateTime dueUtc &&
            dueUtc > utcNow &&
            dueUtc <= utcNow.AddDays(settings.UpcomingReminderDays);

    internal static bool IsReminderDue(Transaction transaction, TransactionReminderSettings settings, DateTime utcNow)
    {
        if (transaction.OutstandingAmount <= 0m)
        {
            return false;
        }

        if (settings.MaxReminders > 0 && transaction.ReminderCount >= settings.MaxReminders)
        {
            return false;
        }

        DateTime nextEligibleUtc;

        if (transaction.ReminderCount == 0)
        {
            var baseline = transaction.DueUtc ?? transaction.CreatedUtc;
            nextEligibleUtc = baseline.AddDays(Math.Max(0, settings.FirstReminderDelayDays));
        }
        else
        {
            var baseline = transaction.LastReminderSentUtc ?? transaction.CreatedUtc;
            nextEligibleUtc = baseline.AddDays(Math.Max(1, settings.ReminderIntervalDays));
        }

        return utcNow >= nextEligibleUtc;
    }
}
