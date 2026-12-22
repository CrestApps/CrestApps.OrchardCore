using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The default <see cref="ISavedPaymentMethodChargeService"/>. Each command runs under a lock of its own on the
/// transaction; the charge is the ledger's <see cref="ITransactionCommandService.ChargeSavedPaymentMethodAsync"/>, which
/// never charges twice for a charge already handed to the provider.
/// </summary>
public sealed class DefaultSavedPaymentMethodChargeService : ISavedPaymentMethodChargeService
{
    internal const string LockPrefix = "Transactions:AutoCharge:";

    private const int ChargesPerSweep = 100;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _transientRetryDelay = TimeSpan.FromHours(1);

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

            // Only a payment method someone named is kept with the charge. The default is looked up again when it is charged,
            // so making another one the default, or removing one, changes what charges already scheduled do.
            transaction.AutoCharge = new TransactionAutoCharge
            {
                SavedPaymentMethodId = named ? savedPaymentMethodId : null,
                SourceSessionId = named ? null : request.SourceSessionId,
                RetryDays = request.RetryDays,
                NextAttemptUtc = request.ChargeOnUtc,
            };
            transaction.AutoCollection = new TransactionAutoCollection
            {
                ProviderKey = card.ProviderKey,
                PaymentMethodDescription = description,
            };

            AddNote(transaction, transaction.AutoCharge.ChargesDefaultPaymentMethod
                ? S["The balance will be charged to the payer's default payment method, now {0}, when it is due.", description].Value
                : S["The balance will be charged to {0} when it is due.", description].Value);

            return true;
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<SavedPaymentMethodChargeResult> ChargeAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        string abandonedReason = null;
        string declinedReason = null;

        var result = await WithTransactionAsync(transactionId, async (transaction, result) =>
        {
            if (transaction.AutoCharge is not { } scheduled)
            {
                result.Fail(S["No charge of a saved payment method is scheduled on this transaction."]);

                return false;
            }

            if (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m)
            {
                // Paid or closed meanwhile: there is nothing left to charge.
                transaction.AutoCharge = null;

                return true;
            }

            var now = _clock.UtcNow;

            if (await FindHoldAsync(transaction, cancellationToken) is { } reason)
            {
                Hold(scheduled, result, reason);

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
            // one that took its place is charged before the balance is handed to the payer.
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

            var charge = transaction.AutoCharge ?? scheduled;

            // The provider's own reason, recorded on the failed charge, says more than the command's summary.
            var failure = string.IsNullOrWhiteSpace(charged.Event?.Reason) ? string.Join(" ", charged.Errors) : charged.Event.Reason;

            transaction.AutoCharge = charge;

            if (current?.PaymentMethod is { } currentMethod)
            {
                // The history, the reminders and the notices name what was charged, not what was the default when it was
                // scheduled.
                transaction.AutoCollection = new TransactionAutoCollection
                {
                    ProviderKey = currentMethod.ProviderKey,
                    PaymentMethodDescription = currentMethod.Describe(),
                };
            }

            charge.Attempts += charged.ChargeStatus == SavedPaymentMethodChargeStatus.Declined ? 1 : 0;
            charge.LastAttemptUtc = now;
            result.ChargeStatus = charged.ChargeStatus;

            switch (charged.ChargeStatus)
            {
                case SavedPaymentMethodChargeStatus.Succeeded:
                case SavedPaymentMethodChargeStatus.Pending:
                    transaction.AutoCharge = null;

                    return true;

                case SavedPaymentMethodChargeStatus.Failed:
                    // Nothing is known about the card: tried again soon, without using up one of its retries.
                    charge.LastFailure = failure;
                    charge.NextAttemptUtc = now.Add(_transientRetryDelay);
                    result.NextAttemptUtc = charge.NextAttemptUtc;

                    return true;

                case SavedPaymentMethodChargeStatus.Declined:
                    charge.LastFailure = failure;

                    // The debt's own retry schedule when its module set one, the reminder settings' otherwise.
                    var delay = charge.RetryDays is not null
                        ? charge.GetRetryDelay(charge.Attempts)
                        : (await _siteService.GetSettingsAsync<TransactionReminderSettings>()).GetChargeRetryDelay(charge.Attempts);

                    if (delay is { } retryDelay)
                    {
                        charge.NextAttemptUtc = now.Add(retryDelay);
                        result.NextAttemptUtc = charge.NextAttemptUtc;
                        declinedReason = charge.LastFailure;

                        return true;
                    }

                    break;

                default:
                    // Needs the cardholder, or was refused before the provider was asked (an expired or removed card).
                    charge.LastFailure = failure;
                    break;
            }

            abandonedReason = charge.LastFailure;
            HandOver(transaction, charge.LastFailure);
            result.HandedOver = true;

            await RecordIssueAsync(transaction, charge.LastFailure, cancellationToken);

            return true;
        }, cancellationToken);

        if (declinedReason is not null && result.Succeeded && result.NextAttemptUtc is { } nextAttemptUtc && result.Transaction is { } declined)
        {
            foreach (var handler in _serviceProvider.GetServices<ITransactionEventHandler>())
            {
                try
                {
                    await handler.AutoChargeDeclinedAsync(declined, declinedReason, nextAttemptUtc, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "The transaction event handler '{Handler}' failed when the charge of transaction '{TransactionId}' was declined.", handler.GetType().FullName, declined.ItemId);
                }
            }
        }

        if (result.HandedOver && result.Transaction is { } handedOver)
        {
            foreach (var handler in _serviceProvider.GetServices<ITransactionEventHandler>())
            {
                try
                {
                    await handler.AutoChargeAbandonedAsync(handedOver, abandonedReason, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "The transaction event handler '{Handler}' failed when the charge of transaction '{TransactionId}' was abandoned.", handler.GetType().FullName, handedOver.ItemId);
                }
            }
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<int> ChargeDueAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var due = await _session.QueryIndex<TransactionIndex>(
                index => index.AutoChargeNextAttemptUtc != null && index.AutoChargeNextAttemptUtc <= utcNow,
                collection: TransactionsConstants.CollectionName)
            .OrderBy(index => index.AutoChargeNextAttemptUtc)
            .Take(ChargesPerSweep)
            .ListAsync(cancellationToken);

        var charged = 0;

        foreach (var transactionId in due.Select(index => index.ItemId).Distinct(StringComparer.Ordinal))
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

                var result = await scope.ServiceProvider.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(transactionId, cancellationToken);

                if (result.ChargeStatus is SavedPaymentMethodChargeStatus.Succeeded or SavedPaymentMethodChargeStatus.Pending)
                {
                    charged++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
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

            transaction.AutoCharge = null;
            transaction.AutoCollection = null;
            AddNote(transaction, S["The scheduled charge of the saved payment method was canceled; the payer pays the balance themselves."].Value);

            return Task.FromResult(true);
        }, cancellationToken);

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
    private void Hold(TransactionAutoCharge scheduled, SavedPaymentMethodChargeResult result, string reason)
    {
        var next = _clock.UtcNow.Add(_transientRetryDelay);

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
    private void HandOver(Transaction transaction, string reason)
    {
        var card = transaction.AutoCollection?.PaymentMethodDescription;

        transaction.AutoCharge = null;
        transaction.AutoCollection = null;

        AddNote(transaction, string.IsNullOrEmpty(reason)
            ? S["{0} was not charged again; the payer is asked to pay the balance.", card ?? S["The saved payment method"].Value].Value
            : S["{0} was not charged again ({1}); the payer is asked to pay the balance.", card ?? S["The saved payment method"].Value, reason].Value);
    }

    private async Task RecordIssueAsync(Transaction transaction, string reason, CancellationToken cancellationToken)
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
                Message = S["The saved payment method could not be charged for {0}, so the payer was asked to pay.", transaction.Title].Value,
                Error = reason,
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = transaction.ItemId,
                Amount = transaction.OutstandingAmount,
                Currency = transaction.Currency,
                CreatedUtc = _clock.UtcNow,
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "The payment issue for the abandoned charge of transaction '{TransactionId}' could not be recorded.", transaction.ItemId);
        }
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
