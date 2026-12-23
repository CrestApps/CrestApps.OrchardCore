using System.Globalization;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Models;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The default <see cref="ISavedPaymentMethodChargeService"/>. Each command runs under a lock of its own on the
/// transaction; the charge is the ledger's <see cref="ITransactionCommandService.ChargeSavedPaymentMethodAsync"/>, which
/// never charges twice for a charge already handed to the provider. A charge in flight keeps its schedule, so one that
/// fails days later is retried or handed to the payer like one declined at once.
/// </summary>
public sealed class DefaultSavedPaymentMethodChargeService : ISavedPaymentMethodChargeService
{
    internal const string LockPrefix = "Transactions:AutoCharge:";

    private const int ChargesPerSweep = 100;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _transientRetryDelay = TimeSpan.FromHours(1);

    // How long a charge waits for another payment of the same balance before a person is asked to look at it.
    private static readonly TimeSpan _longestWait = TimeSpan.FromHours(24);

    // A check of a payment method takes a few banking days, such as with small deposits. Then a person is asked to look at it.
    private static readonly TimeSpan _longestSuspension = TimeSpan.FromDays(7);

    private readonly ITransactionManager _transactionManager;
    private readonly ITransactionCommandService _commands;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public DefaultSavedPaymentMethodChargeService(
        ITransactionManager transactionManager,
        ITransactionCommandService commands,
        IDistributedLock distributedLock,
        ISession session,
        ISiteService siteService,
        IClock clock,
        IServiceProvider serviceProvider,
        ILogger<DefaultSavedPaymentMethodChargeService> logger,
        IStringLocalizer<DefaultSavedPaymentMethodChargeService> stringLocalizer)
    {
        _transactionManager = transactionManager;
        _commands = commands;
        _distributedLock = distributedLock;
        _session = session;
        _siteService = siteService;
        _clock = clock;
        _serviceProvider = serviceProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<SavedPaymentMethodChargeResult> ScheduleAsync(string transactionId, string savedPaymentMethodId, DateTime chargeOnUtc, CancellationToken cancellationToken = default)
        => ScheduleAsync(new SavedPaymentMethodChargeRequest
        {
            TransactionId = transactionId,
            SavedPaymentMethodId = savedPaymentMethodId,
            ChargeOnUtc = chargeOnUtc,
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<SavedPaymentMethodChargeResult> ScheduleAsync(SavedPaymentMethodChargeRequest request, CancellationToken cancellationToken = default)
        => WithTransactionAsync(request?.TransactionId, async (transaction, result) =>
        {
            var savedPaymentMethodId = request.SavedPaymentMethodId;

            if (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m)
            {
                result.Fail(S["This transaction has no outstanding balance to charge."]);

                return false;
            }

            if (_serviceProvider.GetService<ISavedPaymentMethodStore>() is not { } paymentMethods)
            {
                result.Fail(S["Saved payment methods are charged through the 'Checkout' feature. Enable it to charge one."]);

                return false;
            }

            var named = !string.IsNullOrEmpty(savedPaymentMethodId);
            SavedPaymentMethod card;

            if (!named && !string.IsNullOrEmpty(request.SourceSessionId))
            {
                // The card a checkout kept: a guest's card, or the card a plan's or a booking's checkout kept for it.
                var source = await _serviceProvider.GetRequiredService<ICheckoutSessionStore>().GetAsync(request.SourceSessionId, cancellationToken);

                card = source is not null && string.Equals(source.OwnerId ?? string.Empty, transaction.OwnerId ?? string.Empty, StringComparison.Ordinal)
                    ? await CheckoutKeptPaymentMethods.ReadAsync(
                        _serviceProvider.GetRequiredService<IPaymentAttemptStore>(),
                        _serviceProvider.GetServices<ICheckoutSavedPaymentMethodProvider>(),
                        request.SourceSessionId,
                        _logger,
                        cancellationToken)
                    : null;
            }
            else
            {
                // The payer's own payment methods pay it, such as the account an invoice is billed to, then those of the
                // parties that pay for the payer.
                var saved = named
                    ? await paymentMethods.FindByIdAsync(savedPaymentMethodId, cancellationToken)
                    : await FindDefaultAsync(transaction, cancellationToken);

                if (named && !TransactionPaymentMethodOwners.IsOwnedByAny(saved, await GetOwnersAsync(transaction, cancellationToken)))
                {
                    saved = null;
                }

                card = saved?.PaymentMethod;
            }

            if (card is null || card.IsExpired(_clock.UtcNow) || !card.IsOfCurrentMode(_serviceProvider.GetServices<ICheckoutGatewayModeProvider>()))
            {
                result.Fail(S["The payer kept no saved payment method that can be charged."]);

                return false;
            }

            var description = card.Describe();

            // A charge moved to another day starts waiting again then: a payment the payer opens that day has nothing to do
            // with the one that was in the way before.
            var waiting = request.ChargeOnUtc.Date > _clock.UtcNow.Date ? null : transaction.AutoCharge;

            // Only a payment method someone named is kept with the charge. The default is looked up again when it is charged,
            // so making another one the default, or removing one, changes what charges already scheduled do.
            // A charge already in flight stays the one waited for: nothing is charged until it has an outcome.
            transaction.AutoCharge = new TransactionAutoCharge
            {
                SavedPaymentMethodId = named ? savedPaymentMethodId : null,
                SourceSessionId = named ? null : request.SourceSessionId,
                RetryDays = request.RetryDays,
                NextAttemptUtc = request.ChargeOnUtc,
                ProcessingSinceUtc = transaction.AutoCharge?.ProcessingSinceUtc,
                ProcessingAttemptId = transaction.AutoCharge?.ProcessingAttemptId,
                WaitingSinceUtc = waiting?.WaitingSinceUtc,
                WaitingReportedUtc = waiting?.WaitingReportedUtc,
                SuspendedSinceUtc = waiting?.SuspendedSinceUtc,
                SuspensionReportedUtc = waiting?.SuspensionReportedUtc,
                PlannedUtc = request.PlannedUtc,
            };
            transaction.AutoCollection = new TransactionAutoCollection
            {
                ProviderKey = card.ProviderKey,
                PaymentMethodDescription = description,
                KeptAtCheckout = !named && !string.IsNullOrEmpty(request.SourceSessionId),
            };

            AddNote(transaction, transaction.AutoCharge.ChargesDefaultPaymentMethod
                ? S["The balance will be charged to the payer's default payment method, now {0}, when it is due.", description].Value
                : S["The balance will be charged to {0} when it is due.", description].Value);

            return true;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<SavedPaymentMethodChargeResult> ChargeAsync(string transactionId, CancellationToken cancellationToken = default)
        => ChargeAsync(transactionId, dueBy: null, cancellationToken);

    /// <inheritdoc/>
    public Task<SavedPaymentMethodChargeResult> ChargeIfDueAsync(string transactionId, DateTime utcNow, CancellationToken cancellationToken = default)
        => ChargeAsync(transactionId, utcNow, cancellationToken);

    private async Task<SavedPaymentMethodChargeResult> ChargeAsync(string transactionId, DateTime? dueBy, CancellationToken cancellationToken)
    {
        var reactions = new ChargeReactions();

        var result = await WithTransactionAsync(transactionId, async (transaction, result) =>
        {
            if (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m)
            {
                // Paid or closed meanwhile: there is nothing left to charge. The charge that paid it, such as the scheduled
                // one this waited for, took itself off the transaction.
                var isScheduled = transaction.AutoCharge is not null;

                transaction.AutoCharge = null;

                return isScheduled;
            }

            if (transaction.AutoCharge is not { } scheduled)
            {
                result.Fail(S["No charge of a saved payment method is scheduled on this transaction."]);

                return false;
            }

            if (scheduled.NextAttemptUtc > dueBy)
            {
                // Another sweep charged it, or someone moved it to another day, after this one listed it.
                result.NextAttemptUtc = scheduled.NextAttemptUtc;

                return false;
            }

            // A charge that was in flight and has ended by now is this charge's outcome: it is recorded, and the schedule
            // decides when to try again. Only one still open goes on to the command, which asks the provider about it.
            if (!string.IsNullOrEmpty(scheduled.ProcessingAttemptId))
            {
                var ended = await _commands.RecordChargeOutcomeAsync(transaction.ItemId, scheduled.ProcessingAttemptId, cancellationToken);

                if (ended.ChargeStatus is SavedPaymentMethodChargeStatus.Succeeded or SavedPaymentMethodChargeStatus.Declined)
                {
                    transaction = await _transactionManager.FindByIdAsync(transaction.ItemId, cancellationToken) ?? transaction;
                    result.Transaction = transaction;

                    return await ApplyOutcomeAsync(transaction, transaction.AutoCharge ?? scheduled, ended, result, reactions, cancellationToken);
                }
            }

            if (await FindHoldAsync(transaction, cancellationToken) is { } reason)
            {
                // What was sent to the provider before may have taken the money: it is followed to its end, and nothing else is
                // charged.
                if (!string.IsNullOrEmpty(scheduled.ProcessingAttemptId))
                {
                    var finished = await _commands.FinishChargeAsync(transaction.ItemId, scheduled.ProcessingAttemptId, cancellationToken);

                    transaction = await _transactionManager.FindByIdAsync(transaction.ItemId, cancellationToken) ?? transaction;
                    result.Transaction = transaction;
                    scheduled = transaction.AutoCharge ?? scheduled;

                    if (finished.ChargeStatus is SavedPaymentMethodChargeStatus.Succeeded or SavedPaymentMethodChargeStatus.Declined or SavedPaymentMethodChargeStatus.RequiresAuthentication)
                    {
                        return await ApplyOutcomeAsync(transaction, scheduled, finished, result, reactions, cancellationToken);
                    }

                    transaction.AutoCharge = scheduled;
                }

                Hold(scheduled, result, reactions, reason);

                return true;
            }

            // Nobody named a payment method: the payer's default of today. With none left the command is still called, because
            // it first applies money an earlier charge took, and then refuses, which hands the balance to the payer.
            var current = scheduled.ChargesDefaultPaymentMethod
                ? await FindDefaultAsync(transaction, cancellationToken)
                : null;
            var charged = string.IsNullOrEmpty(scheduled.SavedPaymentMethodId) && !string.IsNullOrEmpty(scheduled.SourceSessionId)
                ? await _commands.ChargeKeptPaymentMethodAsync(transaction.ItemId, scheduled.SourceSessionId, cancellationToken)
                : await _commands.ChargeSavedPaymentMethodAsync(transaction.ItemId, current?.ItemId ?? scheduled.SavedPaymentMethodId, cancellationToken);

            // Refused before the provider was asked, for example because the default was removed after it was looked up: the
            // one that took its place is charged before the balance is handed to the payer. The command looks for an earlier
            // payment without an outcome again before it charges, so this can't take the money a second time.
            if (scheduled.ChargesDefaultPaymentMethod &&
                charged.ChargeStatus == SavedPaymentMethodChargeStatus.NotCharged &&
                await FindDefaultAsync(transaction, cancellationToken) is { } replacement &&
                !string.Equals(replacement.ItemId, current?.ItemId, StringComparison.Ordinal))
            {
                current = replacement;
                charged = await _commands.ChargeSavedPaymentMethodAsync(transaction.ItemId, current.ItemId, cancellationToken);
            }

            // The charge saved the transaction it changed, and a save detaches what the session read before, so the
            // transaction is read again: changing the copy read before would put back the balance the charge paid.
            transaction = await _transactionManager.FindByIdAsync(transaction.ItemId, cancellationToken) ?? transaction;
            result.Transaction = transaction;

            if (charged.ChargeStatus == SavedPaymentMethodChargeStatus.NotCharged &&
                (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m))
            {
                // Paid, waived or canceled while the charge waited for its turn: nobody has to pay it another way.
                transaction.AutoCharge = null;

                return true;
            }

            var charge = transaction.AutoCharge ?? scheduled;

            charge.HeldSinceUtc = null;

            if (!charged.IsEarlierPayment && current?.PaymentMethod is { } currentMethod)
            {
                // The history, the reminders and the notices name what was charged, not what was the default when it was
                // scheduled.
                transaction.AutoCollection = new TransactionAutoCollection
                {
                    ProviderKey = currentMethod.ProviderKey,
                    PaymentMethodDescription = currentMethod.Describe(),
                };
            }

            return await ApplyOutcomeAsync(transaction, charge, charged, result, reactions, cancellationToken);
        }, cancellationToken);

        await RaiseAsync(result, reactions, cancellationToken);

        return result;
    }

    /// <inheritdoc/>
    public async Task<SavedPaymentMethodChargeResult> ResolveAsync(string transactionId, string paymentAttemptId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(paymentAttemptId);

        var reactions = new ChargeReactions();

        var result = await WithTransactionAsync(transactionId, async (transaction, result) =>
        {
            var ended = await _commands.RecordChargeOutcomeAsync(transaction.ItemId, paymentAttemptId, cancellationToken);

            result.ChargeStatus = ended.ChargeStatus;

            // Recording it saved the transaction, which detaches the copy read before.
            transaction = await _transactionManager.FindByIdAsync(transaction.ItemId, cancellationToken) ?? transaction;
            result.Transaction = transaction;

            // A charge someone made by hand, and one whose outcome was applied already, leave the schedule alone.
            if (ended.ChargeStatus is not (SavedPaymentMethodChargeStatus.Succeeded or SavedPaymentMethodChargeStatus.Declined) ||
                transaction.AutoCharge is not { } scheduled ||
                !string.Equals(scheduled.ProcessingAttemptId, paymentAttemptId, StringComparison.Ordinal))
            {
                return false;
            }

            return await ApplyOutcomeAsync(transaction, scheduled, ended, result, reactions, cancellationToken);
        }, cancellationToken);

        await RaiseAsync(result, reactions, cancellationToken);

        return result;
    }

    // What the outcome of a charge does to its schedule, whether the provider answered at once or days later.
    private async Task<bool> ApplyOutcomeAsync(
        Transaction transaction,
        TransactionAutoCharge charge,
        TransactionCommandResult charged,
        SavedPaymentMethodChargeResult result,
        ChargeReactions reactions,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        // The provider's own reason, recorded on the failed charge, says more than the command's summary.
        var failure = string.IsNullOrWhiteSpace(charged.Event?.Reason) ? string.Join(" ", charged.Errors) : charged.Event.Reason;

        transaction.AutoCharge = charge;
        result.ChargeStatus = charged.ChargeStatus;

        if (charged.BlockingAttempt is { } blocking)
        {
            charge.WaitingSinceUtc ??= now;
            await ReportWaitingAsync(transaction, charge, blocking, cancellationToken);
        }
        else
        {
            charge.WaitingSinceUtc = null;
            charge.WaitingReportedUtc = null;
        }

        if (charged.IsMethodSuspended)
        {
            charge.SuspendedSinceUtc ??= now;
            await ReportSuspensionAsync(transaction, charge, cancellationToken);
        }
        else
        {
            charge.SuspendedSinceUtc = null;
            charge.SuspensionReportedUtc = null;
        }

        if (charged.ChargeStatus == SavedPaymentMethodChargeStatus.Pending)
        {
            // The charge keeps its place and its retries, and nothing new is charged: it is looked at again until the
            // payment clears, fails, or turns out to be the payer's own.
            charge.NextAttemptUtc = now.Add(_transientRetryDelay);
            result.NextAttemptUtc = charge.NextAttemptUtc;

            if (charged.InFlightAttempt is { } inFlight && !string.Equals(charge.ProcessingAttemptId, inFlight.ItemId, StringComparison.Ordinal))
            {
                charge.ProcessingAttemptId = inFlight.ItemId;
                charge.ProcessingSinceUtc = now;
                charge.LastAttemptUtc = now;

                AddNote(transaction, inFlight.SettlingUtc.HasValue
                    ? S["The payment from {0} is being processed. It can take a few days to clear; reminders wait until then.", transaction.AutoCollection?.PaymentMethodDescription ?? S["the saved payment method"].Value].Value
                    : S["The payment provider hasn't confirmed the payment from {0} yet. It is checked until it is; nothing else is charged and reminders wait until then.", transaction.AutoCollection?.PaymentMethodDescription ?? S["the saved payment method"].Value].Value);
            }

            return true;
        }

        charge.ProcessingAttemptId = null;
        charge.ProcessingSinceUtc = null;
        charge.LastAttemptUtc = now;

        if (charged.ChargeStatus == SavedPaymentMethodChargeStatus.Declined && charged.FailureKind == PaymentFailureKinds.AmountChanged)
        {
            ChargeTheRest(transaction, charge, result, now);

            return true;
        }

        charge.Attempts += charged.ChargeStatus == SavedPaymentMethodChargeStatus.Declined ? 1 : 0;

        switch (charged.ChargeStatus)
        {
            case SavedPaymentMethodChargeStatus.Succeeded:
                transaction.AutoCharge = null;

                return true;

            case SavedPaymentMethodChargeStatus.Failed:
                // Nothing is known about the payment method: tried again soon, without using up one of its retries.
                charge.LastFailure = failure;
                charge.NextAttemptUtc = now.Add(_transientRetryDelay);
                result.NextAttemptUtc = charge.NextAttemptUtc;

                return true;

            case SavedPaymentMethodChargeStatus.Declined:
                charge.LastFailure = failure;

                // Charged before its day because the payer asked: it isn't late, so the day it was planned for is its retry.
                // One that may not be repeated has none.
                if (charge.PlannedUtc is { } plannedUtc && plannedUtc > now && charged.FailureKind != PaymentFailureKinds.NotRepeatable && !NeedsNewMethod(charged.FailureKind))
                {
                    charge.Attempts = 0;
                    charge.NextAttemptUtc = plannedUtc;
                    charge.PlannedUtc = null;
                    result.NextAttemptUtc = plannedUtc;
                    reactions.DeclinedReason = charge.LastFailure;

                    return true;
                }

                if (await GetRetryDelayAsync(charge, charged.FailureKind) is { } retryDelay)
                {
                    charge.NextAttemptUtc = now.Add(retryDelay);
                    result.NextAttemptUtc = charge.NextAttemptUtc;
                    reactions.DeclinedReason = charge.LastFailure;

                    return true;
                }

                break;

            default:
                // Needs the payer, or was refused before the provider was asked (an expired or removed payment method).
                charge.LastFailure = failure;
                break;
        }

        // Why it can't be charged again decides what the payer is asked for.
        var needsNewMethod = NeedsNewMethod(charged.FailureKind);

        reactions.AbandonedReason = charge.LastFailure;
        HandOver(transaction, charge.LastFailure, needsNewMethod);
        result.HandedOver = true;

        await RecordIssueAsync(transaction, charge.LastFailure, needsNewMethod, cancellationToken);

        return true;
    }

    // The payer paid a part another way while the charge was on its way, so it ended before it took anything. Nobody hears
    // of a failure and no retry is used up. The next run charges what is owed then, and checks as for every charge that the
    // payer allowed it; when they didn't, the balance is handed to them and a person is told why.
    private void ChargeTheRest(Transaction transaction, TransactionAutoCharge charge, SavedPaymentMethodChargeResult result, DateTime now)
    {
        if (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m)
        {
            transaction.AutoCharge = null;

            return;
        }

        charge.LastFailure = null;
        charge.NextAttemptUtc = charge.PlannedUtc is { } plannedUtc && plannedUtc > now ? plannedUtc : now.Add(_transientRetryDelay);
        charge.PlannedUtc = null;
        result.NextAttemptUtc = charge.NextAttemptUtc;

        AddNote(transaction, S["The balance changed before {0} was charged, so nothing was taken from it. What is still owed is charged next.", transaction.AutoCollection?.PaymentMethodDescription ?? S["the saved payment method"].Value].Value);
    }

    private static bool NeedsNewMethod(string failureKind)
        => failureKind is PaymentFailureKinds.MethodInvalid or PaymentFailureKinds.AuthorizationRevoked;

    // A charge that waits for another payment is tried every hour and says so on the transaction. One that has waited for a
    // day won't get anywhere by itself, so a person is told what to do, once.
    private async Task ReportWaitingAsync(Transaction transaction, TransactionAutoCharge charge, PaymentAttempt blocking, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        if (charge.WaitingReportedUtc.HasValue ||
            now - charge.WaitingSinceUtc < _longestWait ||
            _serviceProvider.GetService<IPaymentIssueRecorder>() is not { } recorder)
        {
            return;
        }

        if (await recorder.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentUnresolved,
            Message = S["An earlier payment of {0} can't be checked or closed at the payment provider, so the saved payment method hasn't been charged. Look the payment up in the provider's dashboard and cancel it there, and the charge goes on by itself. If the provider can't be asked about it and no money was taken, choose 'Not taken' on the transaction.", transaction.Title].Value,
            Error = blocking.FailureReason,
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
            ProviderKey = blocking.ProviderKey,
            ProviderReference = blocking.ProviderReference ?? blocking.IdempotencyKey,
            Amount = blocking.ExpectedAmount + blocking.ExpectedTaxAmount,
            Currency = blocking.Currency,
            CreatedUtc = now,
        }, cancellationToken))
        {
            charge.WaitingReportedUtc = now;
        }
    }

    // The charge goes on by itself once the payment method is checked, but nothing says that anyone finishes the check.
    private async Task ReportSuspensionAsync(Transaction transaction, TransactionAutoCharge charge, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        if (charge.SuspensionReportedUtc.HasValue ||
            now - charge.SuspendedSinceUtc < _longestSuspension ||
            _serviceProvider.GetService<IPaymentIssueRecorder>() is not { } recorder)
        {
            return;
        }

        if (await recorder.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.AutoChargeFailed,
            Message = S["The saved payment method for {0} is still being checked after a week, so it hasn't been charged. Finish the check and the charge is tried again by itself, or cancel the charge and ask the payer to pay another way.", transaction.Title].Value,
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
            Amount = transaction.OutstandingAmount,
            Currency = transaction.Currency,
            CreatedUtc = now,
        }, cancellationToken))
        {
            charge.SuspensionReportedUtc = now;
        }
    }

    // A kind of failure with a schedule of its own comes first, then the debt's own retry schedule when its module set one,
    // then the reminder settings'.
    private async Task<TimeSpan?> GetRetryDelayAsync(TransactionAutoCharge charge, string failureKind)
    {
        if (_serviceProvider.GetService<IOptions<PaymentFailureRetryOptions>>()?.Value.TryGetDelay(failureKind, charge.Attempts, out var delay) == true)
        {
            return delay;
        }

        return charge.RetryDays is not null
            ? charge.GetRetryDelay(charge.Attempts)
            : (await _siteService.GetSettingsAsync<TransactionReminderSettings>()).GetChargeRetryDelay(charge.Attempts);
    }

    private async Task RaiseAsync(SavedPaymentMethodChargeResult result, ChargeReactions reactions, CancellationToken cancellationToken)
    {
        if (reactions.DeclinedReason is not null && result.Succeeded && result.NextAttemptUtc is { } nextAttemptUtc && result.Transaction is { } declined)
        {
            foreach (var handler in _serviceProvider.GetServices<ITransactionEventHandler>())
            {
                try
                {
                    await handler.AutoChargeDeclinedAsync(declined, reactions.DeclinedReason, nextAttemptUtc, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "The transaction event handler '{Handler}' failed when the charge of transaction '{TransactionId}' was declined.", handler.GetType().FullName, declined.ItemId);
                }
            }
        }

        if (reactions.HeldReason is not null && result.Succeeded && result.Transaction is { } held)
        {
            foreach (var handler in _serviceProvider.GetServices<ITransactionEventHandler>())
            {
                try
                {
                    await handler.AutoChargeHeldAsync(held, reactions.HeldReason, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "The transaction event handler '{Handler}' failed when the charge of transaction '{TransactionId}' was made to wait.", handler.GetType().FullName, held.ItemId);
                }
            }
        }

        if (result.HandedOver && result.Transaction is { } handedOver)
        {
            foreach (var handler in _serviceProvider.GetServices<ITransactionEventHandler>())
            {
                try
                {
                    await handler.AutoChargeAbandonedAsync(handedOver, reactions.AbandonedReason, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "The transaction event handler '{Handler}' failed when the charge of transaction '{TransactionId}' was abandoned.", handler.GetType().FullName, handedOver.ItemId);
                }
            }
        }
    }

    /// <inheritdoc/>
    public async Task<int> ChargeDueAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var due = await GetDueIdsAsync(utcNow, cancellationToken);
        var charged = 0;

        foreach (var transactionId in due.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                // Each charge in a unit of work of its own: a charge refused by the checkout must not take the others
                // with it.
                await using var scope = _serviceProvider.CreateAsyncScope();

                var result = await scope.ServiceProvider.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeIfDueAsync(transactionId, utcNow, cancellationToken);

                if (result.ChargeStatus == SavedPaymentMethodChargeStatus.Succeeded)
                {
                    charged++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // A request to a payment provider that timed out is canceled too, and must not end the sweep: the same
                // transaction would be the first of the next one again.
                _logger.LogError(ex, "The scheduled charge of transaction '{TransactionId}' failed.", transactionId);
            }
        }

        return charged;
    }

    /// <inheritdoc/>
    public Task<SavedPaymentMethodChargeResult> CancelAsync(string transactionId, CancellationToken cancellationToken = default)
        => WithTransactionAsync(transactionId, (transaction, result) =>
        {
            if (transaction.AutoCharge is null)
            {
                return Task.FromResult(false);
            }

            // What was already sent to the payment provider can't be called back.
            var inFlight = !string.IsNullOrEmpty(transaction.AutoCharge.ProcessingAttemptId);

            transaction.AutoCharge = null;
            transaction.AutoCollection = null;
            AddNote(transaction, inFlight
                ? S["The scheduled charge of the saved payment method was canceled. The payment already being processed can't be stopped: it is recorded if it clears, and isn't tried again if it fails."].Value
                : S["The scheduled charge of the saved payment method was canceled; the payer pays the balance themselves."].Value);

            return Task.FromResult(true);
        }, cancellationToken);

    // The transactions to charge, the longest due first. Only their ids are read: each charge reads the transaction itself, in
    // a unit of work of its own.
    private async Task<IEnumerable<string>> GetDueIdsAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        var configuration = _session.Store.Configuration;
        var dialect = configuration.SqlDialect;
        var nextAttempt = dialect.QuoteForColumnName(nameof(TransactionIndex.AutoChargeNextAttemptUtc));

        var builder = new SqlBuilder(configuration.TablePrefix, dialect);
        builder.Select();
        builder.Selector(dialect.QuoteForColumnName(nameof(TransactionIndex.ItemId)));
        builder.Table(
            configuration.TableNameConvention.GetIndexTable(typeof(TransactionIndex), TransactionsConstants.CollectionName),
            alias: null,
            configuration.Schema);
        builder.WhereAnd($"{nextAttempt} <= @UtcNow");
        builder.OrderBy(nextAttempt);
        builder.Take(ChargesPerSweep.ToString(CultureInfo.InvariantCulture));

        var parameters = new DynamicParameters();
        parameters.Add("UtcNow", dialect.TryConvert(utcNow));

        // On the session's connection, without beginning a transaction: on SQLite that would lock the database against the
        // sessions that make the charges.
        await _session.FlushAsync(cancellationToken);
        var connection = await _session.CreateConnectionAsync(cancellationToken);

        return await connection.QueryAsync<string>(new CommandDefinition(
            builder.ToSqlString(),
            parameters,
            _session.CurrentTransaction,
            cancellationToken: cancellationToken));
    }

    // Why another module has the charge wait, or null.
    private async Task<string> FindHoldAsync(Transaction transaction, CancellationToken cancellationToken)
    {
        foreach (var hold in _serviceProvider.GetServices<ITransactionChargeHold>())
        {
            if (await hold.GetReasonAsync(transaction, cancellationToken) is { Length: > 0 } reason)
            {
                return reason;
            }
        }

        return null;
    }

    // The charge waits as it is. It is looked at again later, so those that wait don't keep the sweep from the others.
    private void Hold(TransactionAutoCharge scheduled, SavedPaymentMethodChargeResult result, ChargeReactions reactions, string reason)
    {
        var next = _clock.UtcNow.Add(_transientRetryDelay);

        // While an earlier charge may have taken the money, nobody is asked to pay another way.
        if (scheduled.HeldSinceUtc is null && string.IsNullOrEmpty(scheduled.ProcessingAttemptId))
        {
            scheduled.HeldSinceUtc = _clock.UtcNow;
            reactions.HeldReason = reason;
        }

        if (scheduled.NextAttemptUtc < next)
        {
            scheduled.NextAttemptUtc = next;
        }

        result.NextAttemptUtc = scheduled.NextAttemptUtc;
        result.HeldReason = reason;
    }

    private Task<IReadOnlyList<PartyRef>> GetOwnersAsync(Transaction transaction, CancellationToken cancellationToken)
        => TransactionPaymentMethodOwners.GetAsync(transaction, _serviceProvider.GetService<IPaymentMethodOwnerResolver>(), cancellationToken);

    private async Task<CustomerPaymentMethod> FindDefaultAsync(Transaction transaction, CancellationToken cancellationToken)
        => _serviceProvider.GetService<ISavedPaymentMethodStore>() is { } paymentMethods
            ? await TransactionPaymentMethodOwners.GetDefaultAsync(paymentMethods, await GetOwnersAsync(transaction, cancellationToken), cancellationToken)
            : null;

    // The owner pays it themselves from now on: no card is charged, and the overdue reminders take over.
    private void HandOver(Transaction transaction, string reason, bool needsNewMethod)
    {
        var card = transaction.AutoCollection?.PaymentMethodDescription;

        transaction.AutoCharge = null;
        transaction.AutoCollection = null;

        if (needsNewMethod)
        {
            AddNote(transaction, string.IsNullOrEmpty(reason)
                ? S["{0} can't be charged any more; the payer is asked to pay the balance with another payment method.", card ?? S["The saved payment method"].Value].Value
                : S["{0} can't be charged any more ({1}); the payer is asked to pay the balance with another payment method.", card ?? S["The saved payment method"].Value, reason].Value);

            return;
        }

        AddNote(transaction, string.IsNullOrEmpty(reason)
            ? S["{0} was not charged again; the payer is asked to pay the balance.", card ?? S["The saved payment method"].Value].Value
            : S["{0} was not charged again ({1}); the payer is asked to pay the balance.", card ?? S["The saved payment method"].Value, reason].Value);
    }

    private async Task RecordIssueAsync(Transaction transaction, string reason, bool needsNewMethod, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IPaymentIssueRecorder>() is not { } recorder)
        {
            return;
        }

        try
        {
            await recorder.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.AutoChargeFailed,
                Message = needsNewMethod
                    ? S["The saved payment method can't be charged any more for {0}. Ask the payer for a new payment method.", transaction.Title].Value
                    : S["The saved payment method could not be charged for {0}, so the payer was asked to pay.", transaction.Title].Value,
                Error = reason,
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = transaction.ItemId,
                Amount = transaction.OutstandingAmount,
                Currency = transaction.Currency,
                CreatedUtc = _clock.UtcNow,
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "The payment issue for the abandoned charge of transaction '{TransactionId}' could not be recorded.", transaction.ItemId);
        }
    }

    // What the handlers are told once the outcome is saved.
    private sealed class ChargeReactions
    {
        public string AbandonedReason { get; set; }

        public string DeclinedReason { get; set; }

        // Only when it starts to wait.
        public string HeldReason { get; set; }
    }

    private void AddNote(Transaction transaction, string message)
    {
        var now = _clock.UtcNow;

        transaction.Events.Add(new TransactionEvent
        {
            Id = IdGenerator.GenerateId(),
            CreatedUtc = now,
            Type = TransactionEventType.Note,
            Message = message,
        });
        transaction.UpdatedUtc = now;
    }

    // Runs a command under the transaction's charge lock and saves the transaction when the command changed it.
    private async Task<SavedPaymentMethodChargeResult> WithTransactionAsync(
        string transactionId,
        Func<Transaction, SavedPaymentMethodChargeResult, Task<bool>> command,
        CancellationToken cancellationToken)
    {
        var result = new SavedPaymentMethodChargeResult();

        if (string.IsNullOrEmpty(transactionId))
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockPrefix + transactionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return result.Fail(S["This transaction is already being charged. Try again in a moment."]);
        }

        await using var _ = locker;

        var transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken);

        if (transaction is null)
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        result.Transaction = transaction;

        if (!await command(transaction, result))
        {
            return result;
        }

        // A command that read the transaction again (after a charge saved it) hands back the copy it changed.
        transaction = result.Transaction ?? transaction;

        try
        {
            await _transactionManager.UpdateAsync(transaction, data: null, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            return result.Fail(S["This transaction was changed by someone else meanwhile. Try again."]);
        }

        return result;
    }
}
