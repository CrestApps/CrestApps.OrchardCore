using System.Security.Claims;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Users.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The default <see cref="ITransactionCommandService"/>. Every command runs under a distributed lock on the transaction
/// and saves before the lock is released, so two commands on the same transaction, on one node or several, never
/// overwrite each other. The rules for which command a transaction accepts come from <see cref="TransactionStateMachine"/>.
/// </summary>
public sealed partial class DefaultTransactionCommandService : ITransactionCommandService
{
    internal const string LockPrefix = "Transactions:Command:";
    internal const string ChargeLockPrefix = TransactionsConstants.ChargeLockPrefix;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    // What a canceled attempt says when its charge ended without an answer, before such an attempt was kept open.
    private const string ForgottenChargeReason = "The charge of a saved card was not accepted.";

    private static readonly TimeSpan _forgottenChargeWindow = TimeSpan.FromDays(30);

    // Payment providers replay an idempotency key for at least a day.
    private static readonly TimeSpan _repeatWindow = TimeSpan.FromHours(23);

    // How long after the payer last opened a payment they may still be finishing it, such as approving it at their bank.
    private static readonly TimeSpan _payerActivityWindow = TimeSpan.FromMinutes(30);

    // How long a scheduled charge steps aside for a payer who keeps opening the payment. After that theirs is closed.
    private static readonly TimeSpan _longestPayerWait = TimeSpan.FromHours(2);

    /// <summary>
    /// How long after the provider was last asked for a charge a person can close it as not taken. The provider's own
    /// lists and searches show a new payment only after a while, so an earlier look proves nothing.
    /// </summary>
    internal static readonly TimeSpan NotTakenAfter = TimeSpan.FromHours(2);

    private readonly ITransactionManager _transactionManager;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IUserService _userService;
    private readonly IDisplayNameProvider _displayNameProvider;
    private readonly TransactionDisplayText _displayText;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly TransactionCreditSettlement _credit;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultTransactionCommandService"/> class.
    /// </summary>
    /// <param name="transactionManager">The transaction manager, which raises the lifecycle events on save.</param>
    /// <param name="distributedLock">The lock that serializes commands on one transaction.</param>
    /// <param name="session">The session saved before the lock is released.</param>
    /// <param name="httpContextAccessor">The accessor for the signed-in user recorded as the actor.</param>
    /// <param name="userService">The user service used to name the actor.</param>
    /// <param name="displayNameProvider">The display name provider used to name the actor.</param>
    /// <param name="displayText">The words for stored values, used in timeline messages and to recognize a payment method that collected nothing.</param>
    /// <param name="serviceProvider">The service provider the optional services (payment handlers, reminders, refunds) are resolved from when a command needs them.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DefaultTransactionCommandService(
        ITransactionManager transactionManager,
        IDistributedLock distributedLock,
        ISession session,
        IHttpContextAccessor httpContextAccessor,
        IUserService userService,
        IDisplayNameProvider displayNameProvider,
        TransactionDisplayText displayText,
        IServiceProvider serviceProvider,
        IClock clock,
        ILogger<DefaultTransactionCommandService> logger,
        IStringLocalizer<DefaultTransactionCommandService> stringLocalizer)
    {
        _transactionManager = transactionManager;
        _distributedLock = distributedLock;
        _session = session;
        _httpContextAccessor = httpContextAccessor;
        _userService = userService;
        _displayNameProvider = displayNameProvider;
        _displayText = displayText;
        _serviceProvider = serviceProvider;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
        _credit = new TransactionCreditSettlement(transactionManager, distributedLock, session, serviceProvider, clock, logger, stringLocalizer);
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> RecordOfflinePaymentAsync(string transactionId, decimal amount, string reference, string note, CancellationToken cancellationToken = default)
        => RecordPaymentAsync(transactionId, new TransactionPaymentRequest { Amount = amount, Reference = reference, Note = note }, cancellationToken);

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> RecordPaymentAsync(string transactionId, TransactionPaymentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var amount = request.Amount;
        var reference = request.Reference;
        var note = request.Note;
        string creditEntryId = null;

        var commandResult = await ExecuteAsync(transactionId, async (transaction, result) =>
        {
            if (amount <= 0m)
            {
                result.Fail(S["Enter a payment amount greater than zero."]);

                return null;
            }

            if (!TransactionStateMachine.CanRecordPayment(transaction))
            {
                result.Fail(S["This transaction is no longer collectable, so no payment was recorded."]);

                return null;
            }

            // Round at the currency's own scale so a zero-decimal currency (for example JPY) is never recorded with
            // fractions it cannot be paid in, and an over-payment never leaves a negative balance.
            var applied = CurrencyScale.Round(Math.Min(amount, transaction.OutstandingAmount), transaction.Currency);

            if (applied <= 0m)
            {
                result.Fail(S["The payment amount is too small to record against this transaction."]);

                return null;
            }

            var now = _clock.UtcNow;

            // Money dated after now was not received yet, so it is recorded as received now.
            if (request.ReceivedUtc is DateTime receivedUtc && receivedUtc > now)
            {
                result.Fail(S["The date the payment was received can't be in the future."]);

                return null;
            }

            var excess = Math.Max(0m, CurrencyScale.Round(amount - applied, transaction.Currency));

            if (request.CreditExcess && excess > 0m && !CanKeepCredit(transaction, result))
            {
                return null;
            }

            var trimmedReference = Trim(reference);

            var referenceSuffix = trimmedReference is null
                ? string.Empty
                : S[" Reference: {0}.", trimmedReference].Value;

            var noteSuffix = string.IsNullOrWhiteSpace(note)
                ? string.Empty
                : S[" Note: {0}", note].Value;

            var payment = TransactionPaymentHandlerExtensions.CreatePaymentEvent(
                now,
                applied,
                TransactionsConstants.SettlementMethods.Offline,
                S["An offline payment of {0} {1} was recorded.{2}{3}", CurrencyScale.Format(applied, transaction.Currency), transaction.Currency, referenceSuffix, noteSuffix].Value);

            payment.Reference = trimmedReference;
            // A common method is stored as its stable key, whether it was picked or typed by its label, so reports group it
            // the same in every language.
            payment.PaymentMethod = _displayText.NormalizeOfflinePaymentMethod(request.PaymentMethod);
            payment.ReceivedUtc = request.ReceivedUtc;
            await SetActorAsync(payment);

            if (request.CreditExcess && excess > 0m)
            {
                // The payment is saved first with the credit it keeps marked as waiting; the credit is added after the save,
                // with the payment's id as the reference, so a stop in between is completed later and never adds it twice.
                payment.CreditedAmount = excess;
                payment.CreditChange = excess;
                payment.CreditState = TransactionCreditState.Pending;
                payment.Message += S[" {0} {1} above what was owed is kept as the customer's credit.", CurrencyScale.Format(excess, transaction.Currency), transaction.Currency].Value;
                result.CreditedAmount = excess;
                creditEntryId = payment.Id;
                excess = 0m;
            }

            transaction.Events.Add(payment);

            if (transaction.ApplyPayment(applied, TransactionsConstants.SettlementMethods.Offline, now, S["The transaction was fully paid and settled."].Value))
            {
                transaction.SettlementReference = trimmedReference ?? transaction.SettlementReference;
            }

            result.Event = payment;

            // What was received above what is owed and not kept as credit is not recorded here: the caller decides what
            // becomes of it.
            result.UnappliedAmount = excess;

            return () => RaisePaymentRecordedAsync(transaction, payment, cancellationToken);
        }, saveOnFailure: false, save: true, cancellationToken);

        if (commandResult.Succeeded && creditEntryId is not null)
        {
            await CompleteCreditAsync(commandResult, transactionId, creditEntryId, cancellationToken);
        }

        return commandResult;
    }

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> ApplyCreditAsync(string transactionId, decimal amount, string note, CancellationToken cancellationToken = default)
    {
        string creditEntryId = null;

        var commandResult = await ExecuteAsync(transactionId, async (transaction, result) =>
        {
            if (amount <= 0m)
            {
                result.Fail(S["Enter an amount of credit greater than zero."]);

                return null;
            }

            if (!TransactionStateMachine.CanRecordPayment(transaction))
            {
                result.Fail(S["This transaction is no longer collectable, so no credit was applied."]);

                return null;
            }

            var applied = CurrencyScale.Round(Math.Min(amount, transaction.OutstandingAmount), transaction.Currency);

            if (applied <= 0m)
            {
                result.Fail(S["The amount is too small to apply to this transaction."]);

                return null;
            }

            if (!CanKeepCredit(transaction, result))
            {
                return null;
            }

            // Checked now to refuse at once; the spend after the save is what decides, and takes the payment back if the
            // credit was spent meanwhile.
            var balance = await _serviceProvider.GetRequiredService<ICustomerCreditService>().GetBalanceAsync(transaction.GetPayer(), transaction.Currency, cancellationToken);

            if (balance < applied)
            {
                result.Fail(S["The customer has only {0} {1} of credit.", CurrencyScale.Format(balance, transaction.Currency), transaction.Currency]);

                return null;
            }

            var now = _clock.UtcNow;

            var noteSuffix = string.IsNullOrWhiteSpace(note)
                ? string.Empty
                : S[" Note: {0}", note].Value;

            var payment = TransactionPaymentHandlerExtensions.CreatePaymentEvent(
                now,
                applied,
                TransactionsConstants.SettlementMethods.CustomerCredit,
                S["{0} {1} of the customer's credit was applied.{2}", CurrencyScale.Format(applied, transaction.Currency), transaction.Currency, noteSuffix].Value);

            payment.CreditChange = -applied;
            payment.CreditState = TransactionCreditState.Pending;
            await SetActorAsync(payment);

            transaction.Events.Add(payment);
            transaction.ApplyPayment(applied, TransactionsConstants.SettlementMethods.CustomerCredit, now, S["The transaction was fully paid and settled."].Value);

            result.Event = payment;
            creditEntryId = payment.Id;

            return () => RaisePaymentRecordedAsync(transaction, payment, cancellationToken);
        }, saveOnFailure: false, save: true, cancellationToken);

        if (commandResult.Succeeded && creditEntryId is not null)
        {
            await CompleteCreditAsync(commandResult, transactionId, creditEntryId, cancellationToken);
        }

        return commandResult;
    }

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> ReconcileCreditAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        var result = new TransactionCommandResult();
        var settlement = await _credit.SettleAsync(transactionId, cancellationToken);

        result.Transaction = settlement.Transaction;

        foreach (var (_, reason) in settlement.TakenBack)
        {
            result.Warnings.Add(S["A payment with customer credit was taken back: {0}", reason].Value);
        }

        foreach (var (_, reason) in settlement.Failed)
        {
            result.Warnings.Add(S["A customer credit change could not be made and was recorded as a payment issue: {0}", reason].Value);
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> SetRemindersPausedAsync(string transactionId, bool paused, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(transactionId, async (transaction, result) =>
        {
            if (transaction.RemindersPaused == paused)
            {
                return null;
            }

            var note = new TransactionEvent
            {
                Id = IdGenerator.GenerateId(),
                CreatedUtc = _clock.UtcNow,
                Type = TransactionEventType.Note,
                Message = paused
                    ? S["The scheduled reminders were paused."].Value
                    : S["The scheduled reminders were resumed."].Value,
            };

            await SetActorAsync(note);

            transaction.RemindersPaused = paused;
            transaction.Events.Add(note);
            transaction.UpdatedUtc = note.CreatedUtc;
            result.Event = note;

            return NoFollowUp;
        }, saveOnFailure: false, save: true, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> MarkPaidAsync(string transactionId, string note, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(transactionId, async (transaction, result) =>
        {
            if (!TransactionStateMachine.CanMarkPaid(transaction))
            {
                result.Fail(S["This transaction is no longer collectable, so it was not marked as paid."]);

                return null;
            }

            var now = _clock.UtcNow;

            // Marking paid settles whatever was still owed, so that remainder is the payment it records. What was
            // adjusted is not owed, so it is not counted as paid.
            var settled = transaction.OutstandingAmount;

            var message = string.IsNullOrWhiteSpace(note)
                ? S["The transaction was marked as paid."].Value
                : S["The transaction was marked as paid. Note: {0}", note].Value;

            var payment = TransactionPaymentHandlerExtensions.CreatePaymentEvent(now, settled, TransactionsConstants.SettlementMethods.Offline, message);

            await SetActorAsync(payment);

            transaction.Events.Add(payment);
            transaction.ApplyPayment(settled, TransactionsConstants.SettlementMethods.Offline, now, S["The transaction was fully paid and settled."].Value);
            result.Event = payment;

            if (settled <= 0m)
            {
                return null;
            }

            return () => RaisePaymentRecordedAsync(transaction, payment, cancellationToken);
        }, saveOnFailure: false, save: true, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> CancelAsync(string transactionId, string reason, CancellationToken cancellationToken = default)
        => CancelWhenNotChargedAsync(transactionId, async (transaction, result) =>
        {
            if (!TransactionStateMachine.CanCancel(transaction))
            {
                result.Fail(S["This transaction has already reached a final state and cannot be canceled. Refund it instead if money was collected."]);

                return null;
            }

            return await IsPaymentInFlightAsync(transaction, result, cancellationToken)
                ? null
                : await ApplyCancellationAsync(transaction, result, reason);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<TransactionCommandResult> CancelUnpaidAsync(string transactionId, string reason, CancellationToken cancellationToken = default)
        => CancelWhenNotChargedAsync(transactionId, async (transaction, result) =>
        {
            // Asked again after it succeeded, it changes nothing.
            if (transaction.Status == TransactionStatus.Canceled)
            {
                return NoFollowUp;
            }

            // Decided here, under the transaction's lock: a payment recorded a moment ago is seen, and it is never canceled
            // along with the debt.
            if (transaction.AmountPaid > 0m)
            {
                result.Fail(S["{0} {1} was already paid toward this transaction, so it can't be canceled. Refund the payments or move them to the customer's credit first.", CurrencyScale.Format(transaction.AmountPaid, transaction.Currency), transaction.Currency]);

                return null;
            }

            if (await IsPaymentInFlightAsync(transaction, result, cancellationToken))
            {
                return null;
            }

            if (!TransactionStateMachine.CanCancel(transaction))
            {
                result.Fail(S["This transaction has already reached a final state and cannot be canceled."]);

                return null;
            }

            return await ApplyCancellationAsync(transaction, result, reason);
        }, cancellationToken);

    // Runs a cancellation while no charge of the transaction is being made: one that is about to be sent isn't in flight yet,
    // and would take the money for a debt that no longer exists.
    private async Task<TransactionCommandResult> CancelWhenNotChargedAsync(
        string transactionId,
        Func<Transaction, TransactionCommandResult, Task<Func<Task>>> command,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(transactionId))
        {
            return new TransactionCommandResult().Fail(S["The transaction could not be found."]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(ChargeLockPrefix + transactionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            var busy = new TransactionCommandResult
            {
                Transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken),
            };

            return busy.Fail(busy.Transaction is null
                ? S["The transaction could not be found."].Value
                : S["This transaction is being charged right now, so it can't be canceled. Try again in a moment."].Value);
        }

        await using var _ = locker;

        return await ExecuteAsync(transactionId, command, saveOnFailure: false, save: true, cancellationToken);
    }

    // Money that is on its way can't be stopped, and would arrive for a debt that no longer exists.
    private async Task<bool> IsPaymentInFlightAsync(Transaction transaction, TransactionCommandResult result, CancellationToken cancellationToken)
    {
        if (await FindInFlightAsync(transaction.ItemId, cancellationToken) is null)
        {
            return false;
        }

        result.Fail(S["A payment of this transaction is still being processed, so it can't be canceled yet. Wait until the payment clears or fails."]);

        return true;
    }

    private async Task<Func<Task>> ApplyCancellationAsync(Transaction transaction, TransactionCommandResult result, string reason)
    {
        var now = _clock.UtcNow;
        var trimmedReason = Trim(reason);

        transaction.Status = TransactionStatus.Canceled;
        transaction.UpdatedUtc = now;

        var canceled = new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.Canceled,
            Message = trimmedReason is null
                ? S["The transaction was canceled."].Value
                : S["The transaction was canceled. Reason: {0}", trimmedReason].Value,
            Reason = trimmedReason,
        };

        await SetActorAsync(canceled);

        transaction.Events.Add(canceled);
        result.Event = canceled;

        return null;
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> AdjustAsync(string transactionId, decimal amount, TransactionAdjustmentKind kind, string reason, CancellationToken cancellationToken = default)
        => AdjustAsync(transactionId, new TransactionAdjustmentRequest { Amount = amount, Kind = kind, Reason = reason }, cancellationToken);

    /// <inheritdoc/>
    public Task<TransactionCommandResult> AdjustAsync(string transactionId, TransactionAdjustmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var amount = request.Amount;
        var kind = request.Kind;
        var reason = request.Reason;

        return ExecuteAsync(transactionId, async (transaction, result) =>
        {
            // An adjustment recorded for a document is recorded once, so repeating the command after a failure is safe.
            if (!string.IsNullOrEmpty(request.DocumentId))
            {
                var recorded = transaction.Events.FirstOrDefault(entry =>
                    entry.Type == TransactionEventType.Adjusted &&
                    string.Equals(entry.DocumentKind, request.DocumentKind, StringComparison.Ordinal) &&
                    string.Equals(entry.DocumentId, request.DocumentId, StringComparison.Ordinal) &&
                    !transaction.Events.Any(other => string.Equals(other.ReversesEventId, entry.Id, StringComparison.Ordinal)));

                if (recorded is not null)
                {
                    result.Event = recorded;

                    return NoFollowUp;
                }
            }

            if (!Enum.IsDefined(kind))
            {
                result.Fail(S["Choose why the amount is adjusted."]);

                return null;
            }

            if (amount <= 0m)
            {
                result.Fail(S["Enter an adjustment greater than zero."]);

                return null;
            }

            if (!TransactionStateMachine.CanAdjust(transaction))
            {
                result.Fail(S["This transaction owes nothing more, so it can't be adjusted."]);

                return null;
            }

            var adjusted = CurrencyScale.Round(amount, transaction.Currency);
            var outstanding = CurrencyScale.Round(transaction.OutstandingAmount, transaction.Currency);

            if (adjusted <= 0m)
            {
                result.Fail(S["The adjustment is too small to record against this transaction."]);

                return null;
            }

            // An adjustment lowers what is owed; taking off more than that would turn it into money owed back.
            if (adjusted > outstanding)
            {
                result.Fail(S["An adjustment can't be more than the {0} {1} still owed.", CurrencyScale.Format(outstanding, transaction.Currency), transaction.Currency]);

                return null;
            }

            var now = _clock.UtcNow;
            var trimmedReason = Trim(reason);
            var kindName = _displayText.AdjustmentKindName(kind);
            var formatted = $"{CurrencyScale.Format(adjusted, transaction.Currency)} {transaction.Currency}";

            transaction.AmountAdjusted = CurrencyScale.Round(transaction.AmountAdjusted + adjusted, transaction.Currency);
            transaction.UpdatedUtc = now;

            var adjustment = new TransactionEvent
            {
                Id = IdGenerator.GenerateId(),
                CreatedUtc = now,
                Type = TransactionEventType.Adjusted,
                Amount = adjusted,
                AdjustmentKind = kind,
                Reason = trimmedReason,
                DocumentKind = Trim(request.DocumentKind),
                DocumentId = Trim(request.DocumentId),
                DocumentNumber = Trim(request.DocumentNumber),
                Message = trimmedReason is null
                    ? S["{0} of {1} taken off what is owed.", kindName, formatted].Value
                    : S["{0} of {1} taken off what is owed. Reason: {2}", kindName, formatted, trimmedReason].Value,
            };

            await SetActorAsync(adjustment);

            transaction.Events.Add(adjustment);

            // Nothing left to pay: the transaction is settled and is never reminded again.
            if (transaction.TrySettle(now, S["Nothing is left to pay, so the transaction is settled."].Value))
            {
                transaction.SettlementMethod = TransactionsConstants.SettlementMethods.Adjusted;
            }

            result.Event = adjustment;

            return null;
        }, saveOnFailure: false, save: true, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> ReverseAsync(string transactionId, string eventId, string reason, CancellationToken cancellationToken = default)
    {
        string creditEntryId = null;

        var commandResult = await ExecuteAsync(transactionId, async (transaction, result) =>
        {
            var entry = string.IsNullOrEmpty(eventId)
                ? null
                : transaction.Events.FirstOrDefault(candidate => string.Equals(candidate.Id, eventId, StringComparison.Ordinal));

            if (entry is null)
            {
                result.Fail(S["The entry to take back could not be found on this transaction."]);

                return null;
            }

            if (entry.Type == TransactionEventType.PaymentRecorded && !string.IsNullOrEmpty(entry.PaymentAttemptId))
            {
                result.Fail(S["This payment was taken online. Refund it instead of taking it back."]);

                return null;
            }

            if (!TransactionStateMachine.CanReverse(transaction, entry))
            {
                result.Fail(S["This entry can't be taken back: it was taken back already, or the transaction was canceled or refunded."]);

                return null;
            }

            var trimmedReason = Trim(reason);

            if (trimmedReason is null)
            {
                result.Fail(S["Say why the entry is taken back."]);

                return null;
            }

            // Credit moves back with the entry it belongs to, but only credit that was actually changed: a payment made with
            // credit gives it back, and a payment whose excess was kept as credit takes that credit back.
            var creditBack = entry.CreditState == TransactionCreditState.Settled ? -(entry.CreditChange ?? 0m) : 0m;
            var creditSuffix = string.Empty;

            if (creditBack != 0m)
            {
                if (!CanKeepCredit(transaction, result))
                {
                    return null;
                }

                if (creditBack < 0m)
                {
                    var balance = await _serviceProvider.GetRequiredService<ICustomerCreditService>().GetBalanceAsync(transaction.GetPayer(), transaction.Currency, cancellationToken);

                    if (balance < -creditBack)
                    {
                        result.Fail(S["The customer has only {0} {1} of credit.", CurrencyScale.Format(balance, transaction.Currency), transaction.Currency]);
                        result.Errors.Add(S["The {0} {1} this payment added to the customer's credit must come back with it.", CurrencyScale.Format(-creditBack, transaction.Currency), transaction.Currency].Value);

                        return null;
                    }

                    creditSuffix = S[" The {0} {1} it had added to the customer's credit is taken back.", CurrencyScale.Format(-creditBack, transaction.Currency), transaction.Currency].Value;
                }
                else
                {
                    creditSuffix = S[" {0} {1} is given back to the customer's credit.", CurrencyScale.Format(creditBack, transaction.Currency), transaction.Currency].Value;
                }
            }

            var amount = CurrencyScale.Round(entry.Amount.Value, transaction.Currency);
            var formatted = $"{CurrencyScale.Format(amount, transaction.Currency)} {transaction.Currency}";

            var reversal = TransactionReversal.Apply(
                transaction,
                entry,
                trimmedReason,
                entry.Type == TransactionEventType.PaymentRecorded
                    ? S["The payment of {0} was taken back, so it is owed again. Reason: {1}", formatted, trimmedReason].Value + creditSuffix
                    : S["The adjustment of {0} was taken back, so it is owed again. Reason: {1}", formatted, trimmedReason].Value,
                owed => S["The transaction owes {0} again, so it is no longer settled.", owed].Value,
                _clock.UtcNow);

            if (creditBack != 0m)
            {
                // Saved first, waiting; the credit moves after the save, keyed by the reversal's id.
                reversal.CreditChange = creditBack;
                reversal.CreditState = TransactionCreditState.Pending;
                creditEntryId = reversal.Id;
            }

            await SetActorAsync(reversal);

            result.Event = reversal;

            // Told after the save, so a workflow or webhook never hears of a reversal that was not kept.
            return () => _serviceProvider.GetServices<ITransactionEventHandler>().ReversedAsync(transaction, reversal, entry, _logger, cancellationToken);
        }, saveOnFailure: false, save: true, cancellationToken);

        if (commandResult.Succeeded && creditEntryId is not null)
        {
            await CompleteCreditAsync(commandResult, transactionId, creditEntryId, cancellationToken);
        }

        return commandResult;
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> SendInvoiceAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(transactionId, async (transaction, result) =>
        {
            var reminderService = _serviceProvider.GetService<ITransactionReminderService>();

            if (reminderService is null)
            {
                result.Fail(S["Invoices are sent by the 'Transaction reminders' feature. Enable it to send invoices."]);

                return null;
            }

            if (transaction.AutoCollection is not null)
            {
                result.Fail(S["This transaction is charged automatically, so it isn't invoiced."]);

                return null;
            }

            if (!TransactionStateMachine.CanSendInvoice(transaction))
            {
                result.Fail(S["This transaction has no outstanding balance, so no invoice was sent."]);

                return null;
            }

            var invoiceNumber = transaction.InvoiceNumber;

            if (!await reminderService.SendInvoiceAsync(transaction, cancellationToken))
            {
                result.Fail(S["The invoice could not be sent. The owner may not have a notification channel configured."]);

                // An invoice number issued for a notice that could not be delivered is kept, so the next attempt sends
                // the same number.
                if (string.Equals(invoiceNumber, transaction.InvoiceNumber, StringComparison.Ordinal))
                {
                    return null;
                }

                return NoFollowUp;
            }

            result.Event = transaction.Events.LastOrDefault(evt => evt.Type == TransactionEventType.InvoiceSent);

            return null;
        }, saveOnFailure: true, save: true, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> RefundAsync(string transactionId, decimal? amount, string reason, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(transactionId, async (transaction, result) =>
        {
            var refundService = _serviceProvider.GetService<ICheckoutRefundService>();
            var attemptStore = _serviceProvider.GetService<IPaymentAttemptStore>();
            var refundStore = _serviceProvider.GetService<IPaymentRefundStore>();

            if (refundService is null || attemptStore is null || refundStore is null)
            {
                result.Fail(S["Refunds are issued through the 'Checkout' feature. Enable it to refund a transaction."]);

                return null;
            }

            var refundable = await GetRefundableAttemptsAsync(transaction, attemptStore, refundStore, cancellationToken);
            var left = CheckRefund(transaction, amount, refundable, result);

            if (!result.Succeeded)
            {
                return null;
            }

            // Newest payment first, each up to what it still has to give back, until the amount is refunded. A refund that
            // fails stops there: what it was meant to give back never goes to an older payment instead.
            foreach (var (attempt, remaining, shared, _) in refundable)
            {
                if (left <= 0m)
                {
                    break;
                }

                var portion = Math.Min(left, remaining);
                PaymentRefund refund;

                try
                {
                    refund = await refundService.RequestRefundAsync(
                        new RequestPaymentRefundContext
                        {
                            SessionId = attempt.SessionId,
                            OriginalTransactionId = attempt.TransactionId,
                            Amount = portion,
                            Reason = Trim(reason),

                            // A payment that settled several transactions gives back only this one's share, and the
                            // refund is recorded on this one.
                            ReferenceType = shared ? TransactionsConstants.ReferenceTypes.Transaction : null,
                            ReferenceId = shared ? transaction.ItemId : null,
                        },
                        cancellationToken);
                }
                catch (InvalidOperationException ex)
                {
                    _logger.LogWarning(ex, "The refund of payment attempt '{AttemptId}' for transaction '{TransactionId}' was refused.", attempt.ItemId, transaction.ItemId);

                    result.Fail(S["The refund of a payment couldn't be started. Another refund for it may still be in progress. Try again in a moment."]);

                    break;
                }

                result.Refunds.Add(refund);

                if (refund.Status is RefundStatus.Failed or RefundStatus.Canceled)
                {
                    result.Fail(S["A refund of {0} {1} failed: {2}", CurrencyScale.Format(portion, transaction.Currency), transaction.Currency, refund.FailureReason ?? S["The provider did not say why."].Value]);

                    break;
                }

                left = CurrencyScale.Round(left - portion, transaction.Currency);
            }

            if (left > 0m && result.Succeeded)
            {
                result.Fail(S["{0} {1} could not be refunded.", CurrencyScale.Format(left, transaction.Currency), transaction.Currency]);
            }

            // The refund handlers record each refund on the transaction and save it themselves, so it is read again.
            result.Transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken) ?? transaction;

            return NoFollowUp;
        }, saveOnFailure: true, save: false, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> CheckRefundAsync(string transactionId, decimal? amount, CancellationToken cancellationToken = default)
    {
        var result = new TransactionCommandResult();

        if (string.IsNullOrEmpty(transactionId) ||
            await _transactionManager.FindByIdAsync(transactionId, cancellationToken) is not { } transaction)
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        result.Transaction = transaction;

        if (_serviceProvider.GetService<ICheckoutRefundService>() is null ||
            _serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore ||
            _serviceProvider.GetService<IPaymentRefundStore>() is not { } refundStore)
        {
            return result.Fail(S["Refunds are issued through the 'Checkout' feature. Enable it to refund a transaction."]);
        }

        CheckRefund(transaction, amount, await GetRefundableAttemptsAsync(transaction, attemptStore, refundStore, cancellationToken), result);

        return result;
    }

    // The amount a refund gives back, or an error on the result when it can't start. Everything known before money moves is
    // checked here, so a refund that can't be finished gives back nothing rather than a part.
    private decimal CheckRefund(
        Transaction transaction,
        decimal? amount,
        List<(PaymentAttempt Attempt, decimal Remaining, bool Shared, bool WaitsToBeSettled)> refundable,
        TransactionCommandResult result)
    {
        if (amount is <= 0m)
        {
            result.Fail(S["Enter an amount greater than zero."]);

            return 0m;
        }

        var totalRefundable = CurrencyScale.Round(refundable.Sum(entry => entry.Remaining), transaction.Currency);

        if (totalRefundable <= 0m)
        {
            result.Fail(S["Nothing paid online for this transaction can be refunded."]);

            return 0m;
        }

        var asked = amount.HasValue
            ? CurrencyScale.Round(amount.Value, transaction.Currency)
            : totalRefundable;

        if (asked > totalRefundable)
        {
            result.Fail(S["Only {0} {1} paid for this transaction can still be refunded.", CurrencyScale.Format(totalRefundable, transaction.Currency), transaction.Currency]);

            return 0m;
        }

        // A refund waiting to be settled by hand must be closed before another one starts for the same payment. What that
        // payment was meant to give back never goes to an older one instead.
        var left = asked;

        foreach (var (_, remaining, _, waitsToBeSettled) in refundable)
        {
            if (left <= 0m)
            {
                break;
            }

            if (waitsToBeSettled)
            {
                result.Fail(S["A refund of this transaction's payment is waiting to be settled by hand. Mark it settled on the 'Refunds' page before starting another."]);

                return 0m;
            }

            left = CurrencyScale.Round(left - remaining, transaction.Currency);
        }

        return asked;
    }

    /// <inheritdoc/>
    public Task<TransactionCommandResult> ChargeSavedPaymentMethodAsync(string transactionId, string savedPaymentMethodId, CancellationToken cancellationToken = default)
        => ChargeCardAsync(transactionId, async (transaction, paymentMethods, sessionStore) =>
        {
            var saved = string.IsNullOrEmpty(savedPaymentMethodId)
                ? null
                : await paymentMethods.FindByIdAsync(savedPaymentMethodId, cancellationToken);

            // Only a payment method of the payer (or of a party that pays for it) may pay the transaction: an identifier
            // can name anyone's payment method.
            if (saved?.PaymentMethod is null ||
                !TransactionPaymentMethodOwners.IsOwnedByAny(saved, await TransactionPaymentMethodOwners.GetAsync(transaction, _serviceProvider.GetService<IPaymentMethodOwnerResolver>(), cancellationToken)))
            {
                return (null, null, S["The saved payment method could not be found among those the transaction's payer kept."].Value);
            }

            return (saved.PaymentMethod, saved.ItemId, null);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<TransactionCommandResult> ChargeKeptPaymentMethodAsync(string transactionId, string sourceSessionId, CancellationToken cancellationToken = default)
        => ChargeCardAsync(transactionId, async (transaction, paymentMethods, sessionStore) =>
        {
            var source = string.IsNullOrEmpty(sourceSessionId)
                ? null
                : await sessionStore.GetAsync(sourceSessionId, cancellationToken);

            // Only a checkout of the transaction's own owner (a guest's for a guest's transaction) lends its card.
            if (source is null || !string.Equals(source.OwnerId ?? string.Empty, transaction.OwnerId ?? string.Empty, StringComparison.Ordinal))
            {
                return (null, null, S["The checkout that kept the payment method could not be found for the transaction's owner."].Value);
            }

            var card = _serviceProvider.GetService<IPaymentAttemptStore>() is { } attempts
                ? await CheckoutKeptPaymentMethods.ReadAsync(attempts, _serviceProvider.GetServices<ICheckoutSavedPaymentMethodProvider>(), sourceSessionId, _logger, cancellationToken)
                : null;

            return card is null
                ? (null, null, S["No payment method was kept when the checkout was paid."].Value)
                : (card, null, null);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<TransactionCommandResult> FinishChargeAsync(string transactionId, string paymentAttemptId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(paymentAttemptId);

        return ChargeCardAsync(transactionId, resolveCard: null, cancellationToken, paymentAttemptId);
    }

    // Charges a transaction to a payment method the resolver finds: one the payer saved, or the one a checkout kept. With an
    // attempt to finish, only that one is looked at, and nothing is charged after it.
    private async Task<TransactionCommandResult> ChargeCardAsync(
        string transactionId,
        Func<Transaction, ISavedPaymentMethodStore, ICheckoutSessionStore, Task<(SavedPaymentMethod Card, string SavedId, string Error)>> resolveCard,
        CancellationToken cancellationToken,
        string finishedAttemptId = null)
    {
        var result = new TransactionCommandResult();
        var checkoutEngine = _serviceProvider.GetService<ICheckoutEngine>();
        var sessionStore = _serviceProvider.GetService<ICheckoutSessionStore>();
        var paymentMethods = _serviceProvider.GetService<ISavedPaymentMethodStore>();

        if (checkoutEngine is null || sessionStore is null || paymentMethods is null)
        {
            return result.Fail(S["Saved payment methods are charged through the 'Checkout' feature. Enable it to charge one."]);
        }

        if (string.IsNullOrEmpty(transactionId))
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        // Its own lock, not the command lock: completing the checkout records the payment through the commands, which
        // take the command lock themselves.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(ChargeLockPrefix + transactionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // Someone is charging it right now: tried again soon, and no other payment method is charged instead.
            result.ChargeStatus = SavedPaymentMethodChargeStatus.Failed;

            return result.Fail(S["This transaction is already being charged. Try again in a moment."]);
        }

        await using var _ = locker;

        // The balance may have been paid or waived while the lock was waited for.
        var transaction = await ReadFreshAsync(transactionId, cancellationToken);

        if (transaction is null)
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        result.Transaction = transaction;

        if (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m)
        {
            return result.Fail(S["This transaction has no outstanding balance to charge."]);
        }

        // Lets this charge's own checkout begin while the same check refuses anyone else's.
        using var charging = _serviceProvider.GetService<TransactionsBeingCharged>()?.Begin(transaction.ItemId);

        // One payment at a time for a debt: an earlier one without an outcome is asked about, and repeated with its own
        // idempotency key when it was never answered, but never replaced by a new charge.
        if (await FinishEarlierPaymentsAsync(result, transaction, checkoutEngine, sessionStore, paymentMethods, finishedAttemptId, cancellationToken) is { } unfinished)
        {
            unfinished.IsEarlierPayment = true;

            return unfinished;
        }

        if (finishedAttemptId is not null)
        {
            return await RecordChargeOutcomeAsync(transactionId, finishedAttemptId, cancellationToken);
        }

        // What an earlier payment settled was saved, which detaches what was read before.
        transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken) ?? transaction;
        result.Transaction = transaction;

        if (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m)
        {
            result.IsEarlierPayment = true;

            return await ChargedAsync(result, transactionId, completed: true, chargedId: null, paymentMethods, cancellationToken);
        }

        // Money an earlier charge took is applied before anything else: recording it can be interrupted after the
        // provider took it, and charging again on the strength of the unrecorded balance would take it twice.
        if (_serviceProvider.GetService<IPaymentAttemptStore>() is { } attemptStore &&
            _serviceProvider.GetService<ITransactionSettlementService>() is { } settlement)
        {
            var taken = (await attemptStore.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transaction.ItemId, cancellationToken))
                .Where(attempt => attempt.State == PaymentAttemptState.Succeeded)
                .ToArray();

            if (taken.Length > 0 && await settlement.ApplyAsync(transaction, taken, taken[^1].SessionId, cancellationToken))
            {
                transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken) ?? transaction;
                result.Transaction = transaction;

                if (!TransactionStateMachine.CanRecordPayment(transaction) || transaction.OutstandingAmount <= 0m)
                {
                    result.IsEarlierPayment = true;

                    return await ChargedAsync(result, transactionId, completed: true, chargedId: null, paymentMethods, cancellationToken);
                }
            }
        }

        var (card, savedId, cardError) = await resolveCard(transaction, paymentMethods, sessionStore);

        if (card is null)
        {
            return result.Fail(cardError ?? S["The saved payment method could not be found."].Value);
        }

        if (card.IsExpired(_clock.UtcNow))
        {
            return result.Fail(S["The saved payment method has expired, so it was not charged."]);
        }

        if (!card.IsOfCurrentMode(_serviceProvider.GetServices<ICheckoutGatewayModeProvider>()))
        {
            return result.Fail(S["The saved payment method was kept in the payment provider's other mode, test or live, so it was not charged."]);
        }

        if (card.IsSuspended)
        {
            // It is still what the payer allowed payments from: tried again later, and no other one is charged instead.
            result.ChargeStatus = SavedPaymentMethodChargeStatus.Failed;
            result.IsMethodSuspended = true;

            return result.Fail(S["{0} is being checked again, so it was not charged.", card.Describe()]);
        }

        // A checkout nobody paid yet is closed, so it can't be paid later by accident. One that is busy may be taking a
        // payment right now, so nothing is charged until it isn't.
        var previous = await sessionStore.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transaction.ItemId, cancellationToken: cancellationToken);

        if (previous?.Status == CheckoutSessionStatus.Pending)
        {
            var closed = await checkoutEngine.CancelAsync(previous.SessionId, "Replaced by a charge of a saved payment method.", cancellationToken);

            if (closed?.Status == CheckoutCompletionStatus.Pending || await HasOpenAttemptAsync(previous.SessionId, cancellationToken))
            {
                return await ChargedAsync(result, transactionId, completed: false, chargedId: null, paymentMethods, cancellationToken);
            }
        }

        var session = await checkoutEngine.StartAsync(
            new StartCheckoutRequest
            {
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = transaction.ItemId,
                OwnerId = transaction.OwnerId,
            },
            cancellationToken);

        return await BeginChargeAsync(result, transactionId, session.SessionId, card, card.Describe(), savedId, repeatsUnanswered: false, checkoutEngine, paymentMethods, cancellationToken);
    }

    // Asks the provider to charge the payment method for the checkout, and says how it ended.
    private async Task<TransactionCommandResult> BeginChargeAsync(
        TransactionCommandResult result,
        string transactionId,
        string sessionId,
        SavedPaymentMethod card,
        string description,
        string savedId,
        bool repeatsUnanswered,
        ICheckoutEngine checkoutEngine,
        ISavedPaymentMethodStore paymentMethods,
        CancellationToken cancellationToken)
    {
        var outcome = await checkoutEngine.BeginPaymentAsync(
            sessionId,
            new BeginPaymentOptions
            {
                ProviderKey = card.ProviderKey,
                ProviderData = CheckoutPaymentDataKeys.ForOffSessionCharge(card),
            },
            cancellationToken);

        SavedPaymentMethodChargeStatus status;
        string reason;

        if (outcome.Succeeded)
        {
            var completion = await checkoutEngine.TryCompleteAsync(sessionId, cancellationToken);

            // The provider took the charge, so while its payment is open the money may be taken, whatever kept the checkout
            // from completing.
            if (completion.IsCompleted || completion.Status == CheckoutCompletionStatus.Pending || await HasOpenAttemptAsync(sessionId, cancellationToken))
            {
                return await ChargedAsync(result, transactionId, completion.IsCompleted, savedId, paymentMethods, cancellationToken);
            }

            status = SavedPaymentMethodChargeStatus.Declined;
            reason = completion.ErrorMessage;
        }
        else if (outcome.OutcomeUnknown || (repeatsUnanswered && !outcome.Declined && !outcome.RequiresAuthentication))
        {
            // The provider may have taken the money. The checkout and its attempt stay open: they are asked about, and
            // repeated with the same idempotency key, until the provider says what happened. Repeating an unanswered charge,
            // anything but a refusal of the money leaves it that way: a busy checkout, a provider that is turned off or a
            // check that refused the payment stopped the repeat before the provider was asked, and say nothing about it.
            return await ChargedAsync(result, transactionId, completed: false, chargedId: null, paymentMethods, cancellationToken);
        }
        else
        {
            await checkoutEngine.CancelAsync(sessionId, "The charge of a saved payment method was not accepted.", cancellationToken);

            status = outcome.RequiresAuthentication
                ? SavedPaymentMethodChargeStatus.RequiresAuthentication
                : outcome.Declined
                    ? SavedPaymentMethodChargeStatus.Declined
                    : SavedPaymentMethodChargeStatus.Failed;

            reason = outcome.ProviderErrorMessage ?? outcome.ErrorMessage;
        }

        var attempt = await FindLastAttemptAsync(sessionId, cancellationToken);
        var recorded = await RecordChargeFailureAsync(transactionId, description, status, reason, attempt?.ItemId, amount: null, cancellationToken);

        recorded.FailureKind = outcome.FailureKind ?? attempt?.FailureKind;

        return recorded;
    }

    // Gives every payment of the transaction without an outcome one more chance to have one. Returns what the charge
    // reports when one is still open, or ended without paying just now; null when nothing stands in the way of a charge.
    private async Task<TransactionCommandResult> FinishEarlierPaymentsAsync(
        TransactionCommandResult result,
        Transaction transaction,
        ICheckoutEngine checkoutEngine,
        ICheckoutSessionStore sessionStore,
        ISavedPaymentMethodStore paymentMethods,
        string onlyAttemptId,
        CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore)
        {
            return null;
        }

        var attempts = (await attemptStore.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transaction.ItemId, cancellationToken) ?? [])
            .Where(attempt => onlyAttemptId is null || string.Equals(attempt.ItemId, onlyAttemptId, StringComparison.Ordinal))
            .ToArray();

        var (withoutOutcome, isProcessing) = await RecoverForgottenChargesAsync(attempts, attemptStore, cancellationToken);

        if (withoutOutcome is not null)
        {
            result.BlockingAttempt = withoutOutcome;
            result.ChargeStatus = SavedPaymentMethodChargeStatus.Failed;

            return result.Fail(isProcessing
                ? S["An earlier charge of this balance is still being processed by the payment provider, so nothing was charged. It is recorded when it clears."].Value
                : S["An earlier charge of this balance couldn't be looked up at the payment provider, so nothing was charged. Try again later."].Value);
        }

        var open = attempts.Where(attempt => attempt.IsOpen()).ToList();

        // One payment of several balances names none of them, so it isn't among the transaction's own.
        if (onlyAttemptId is null)
        {
            open.AddRange(await FindSharedOpenAsync(attemptStore, transaction.ItemId, cancellationToken));
        }

        foreach (var earlier in open)
        {
            var wasInFlight = earlier.IsInFlight();

            if (!wasInFlight &&
                (await sessionStore.GetAsync(earlier.SessionId, cancellationToken))?.Status == CheckoutSessionStatus.Pending)
            {
                // Never handed to the provider: its checkout is closed below rather than waited for.
                continue;
            }

            var completion = await checkoutEngine.TryCompleteAsync(earlier.SessionId, cancellationToken);
            var attempt = await attemptStore.FindByIdAsync(earlier.ItemId, cancellationToken) ?? earlier;

            if (attempt.IsOpen())
            {
                if (attempt.IsUnanswered && attempt.IsOffSession && await CanRepeatAsync(attempt, transaction, sessionStore, cancellationToken))
                {
                    return await BeginChargeAsync(
                        result,
                        transaction.ItemId,
                        attempt.SessionId,
                        new SavedPaymentMethod
                        {
                            ProviderKey = attempt.ProviderKey,
                            CustomerReference = attempt.CustomerReference,
                            PaymentMethodReference = attempt.PaymentMethodReference,
                        },
                        transaction.AutoCollection?.PaymentMethodDescription ?? S["the saved payment method"].Value,
                        savedId: null,
                        repeatsUnanswered: true,
                        checkoutEngine,
                        paymentMethods,
                        cancellationToken);
                }

                if (completion?.Status is CheckoutCompletionStatus.Canceled or CheckoutCompletionStatus.Failed && !wasInFlight)
                {
                    // The checkout ended long ago and the provider still holds a payment nobody confirmed. It can't be paid
                    // through that checkout any more, and is given back if it ever is.
                    continue;
                }

                if (!attempt.IsInFlight())
                {
                    if (await StepAsideForPayerAsync(attempt, transaction, attemptStore, checkoutEngine, cancellationToken) is not { } reason)
                    {
                        continue;
                    }

                    result.BlockingAttempt = attempt;
                    result.ChargeStatus = SavedPaymentMethodChargeStatus.Failed;

                    return result.Fail(reason);
                }

                return await ChargedAsync(result, transaction.ItemId, completed: false, chargedId: null, paymentMethods, cancellationToken);
            }

            if (wasInFlight && attempt.State is PaymentAttemptState.Failed or PaymentAttemptState.Canceled)
            {
                // It ended without paying: that is the outcome of this charge, so the schedule decides when to try again.
                return await RecordOutcomeAsync(transaction.ItemId, attempt, cancellationToken);
            }
        }

        return null;
    }

    // The payer opened a payment in their browser and it isn't paid. Returns null once it is closed at the provider, so nobody
    // can finish it after the saved payment method was charged, and otherwise why the charge waits. A payer who opened it a
    // moment ago may be approving it at their bank, so the charge steps aside for them, but not for as long as they like.
    private async Task<string> StepAsideForPayerAsync(
        PaymentAttempt attempt,
        Transaction transaction,
        IPaymentAttemptStore attemptStore,
        ICheckoutEngine checkoutEngine,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var waitedEnough = transaction.AutoCharge?.WaitingSinceUtc is { } waitingSinceUtc && now - waitingSinceUtc >= _longestPayerWait;

        if (!waitedEnough && now - (attempt.AskedUtc ?? attempt.UpdatedUtc) < _payerActivityWindow)
        {
            return S["The payer opened a payment of this balance a moment ago and may still be finishing it, so nothing was charged. Try again in half an hour."].Value;
        }

        await checkoutEngine.CloseUnpaidAsync(attempt.SessionId, "Replaced by a charge of a saved payment method.", cancellationToken);

        if ((await attemptStore.FindByIdAsync(attempt.ItemId, cancellationToken) ?? attempt).State is PaymentAttemptState.Canceled or PaymentAttemptState.Failed)
        {
            return null;
        }

        return S["A payment the payer opened for this balance couldn't be closed at the payment provider, so nothing was charged. Try again later."].Value;
    }

    // The payments without an outcome that pay this transaction together with others.
    private async Task<List<PaymentAttempt>> FindSharedOpenAsync(IPaymentAttemptStore attemptStore, string transactionId, CancellationToken cancellationToken)
    {
        var shared = new List<PaymentAttempt>();

        foreach (var attempt in await attemptStore.GetOpenAsync(TransactionsConstants.ReferenceTypes.Transaction, withoutReferenceId: true, cancellationToken) ?? [])
        {
            if (attempt.IsOpen() &&
                (await SharedPaymentAttempts.GetTransactionIdsAsync(_serviceProvider, attempt, cancellationToken)).Contains(transactionId, StringComparer.Ordinal))
            {
                shared.Add(attempt);
            }
        }

        return shared;
    }

    // Repeating a charge the provider never answered returns what became of the first one, but only while the provider
    // remembers its idempotency key, and only while the debt is still what was charged.
    private async Task<bool> CanRepeatAsync(PaymentAttempt attempt, Transaction transaction, ICheckoutSessionStore sessionStore, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(attempt.PaymentMethodReference) ||
            _clock.UtcNow - attempt.CreatedUtc > _repeatWindow ||
            transaction.OutstandingAmount < CurrencyScale.Round(attempt.ExpectedAmount + attempt.ExpectedTaxAmount, transaction.Currency))
        {
            return false;
        }

        return (await sessionStore.GetAsync(attempt.SessionId, cancellationToken))?.Status is
            CheckoutSessionStatus.Pending or
            CheckoutSessionStatus.AwaitingProvider or
            CheckoutSessionStatus.PaymentPending;
    }

    // Before a charge that got no answer was kept open, it was recorded as canceled as soon as the provider's search didn't
    // find it, which it often doesn't for a minute. Those charges are looked up once more before the debt is charged again.
    // Returns one that couldn't be looked up or that the provider is still processing, because its money may have been taken.
    private async Task<(PaymentAttempt Attempt, bool IsProcessing)> RecoverForgottenChargesAsync(
        PaymentAttempt[] attempts,
        IPaymentAttemptStore attemptStore,
        CancellationToken cancellationToken)
    {
        foreach (var attempt in attempts.Where(IsForgotten))
        {
            // One the provider is still processing may take the money yet. It is looked up again until that has an outcome, which
            // a reference found on the way must not stop.
            var answer = await AskProviderAsync(attempt, cancellationToken);

            if (answer is null || answer.Status == PaymentStatus.Processing)
            {
                attempt.ProviderReference = null;

                return (attempt, answer is not null);
            }

            await RecoverAsync(attempt, answer, attemptStore, cancellationToken);
        }

        return (null, false);
    }

    // Asks the provider what became of a payment. Returns null when it couldn't be asked, or can't know yet.
    private async Task<PaymentVerificationResult> AskProviderAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<ICheckoutPaymentProviderResolver>()?.GetProvider(attempt.ProviderKey) is not { } provider)
        {
            return null;
        }

        if (IsForgotten(attempt))
        {
            // Only charges of a saved payment method were forgotten, by a version that didn't record that yet. A provider says
            // that a payment is settling only when nobody can still be paying it in a browser.
            attempt.IsOffSession = true;
        }

        try
        {
            var answer = await provider.VerifyAsync(
                new VerifyPaymentContext
                {
                    Session = _serviceProvider.GetService<ICheckoutSessionStore>() is { } sessionStore
                        ? await sessionStore.GetAsync(attempt.SessionId, cancellationToken)
                        : null,
                    Attempt = attempt,
                },
                cancellationToken);

            return answer is { Status: PaymentStatus.Unknown, CouldNotCheck: true } ? null : answer;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Payment attempt '{AttemptId}' of transaction '{TransactionId}' couldn't be looked up at the payment provider.", attempt.ItemId, attempt.ReferenceId);

            return null;
        }
    }

    // Keeps what the provider said about a payment an earlier version forgot.
    private async Task RecoverAsync(PaymentAttempt attempt, PaymentVerificationResult answer, IPaymentAttemptStore attemptStore, CancellationToken cancellationToken)
    {
        if (answer.Status == PaymentStatus.Succeeded &&
            !string.IsNullOrEmpty(answer.TransactionId) &&
            string.Equals(answer.Currency, attempt.Currency, StringComparison.OrdinalIgnoreCase))
        {
            // Applied to the transaction with every other payment taken for it.
            attempt.State = PaymentAttemptState.Succeeded;
            attempt.TransactionId = answer.TransactionId;
            attempt.GatewayMode = answer.GatewayMode;
            attempt.ConfirmedAmount = answer.Amount;
            attempt.ConfirmedTaxAmount = answer.TaxAmount;
            attempt.FailureReason = null;

            await attemptStore.UpdateAsync(attempt, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            _logger.LogWarning("Payment attempt '{AttemptId}' had been recorded as canceled, but the provider took the money. It is applied to transaction '{TransactionId}'.", attempt.ItemId, attempt.ReferenceId);
        }
        else if (!string.IsNullOrEmpty(attempt.ProviderReference))
        {
            // Found, but not paid: it isn't looked up again.
            await attemptStore.UpdateAsync(attempt, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }
    }

    private bool IsForgotten(PaymentAttempt attempt)
        => attempt.State == PaymentAttemptState.Canceled &&
            string.IsNullOrEmpty(attempt.ProviderReference) &&
            string.Equals(attempt.FailureReason, ForgottenChargeReason, StringComparison.Ordinal) &&
            _clock.UtcNow - attempt.CreatedUtc < _forgottenChargeWindow;

    // The payment that has kept a scheduled charge waiting for so long that a person was asked to look at it. It isn't in
    // flight: the payer opened it, or an earlier version forgot it.
    private async Task<PaymentAttempt> FindBlockingAsync(Transaction transaction, IPaymentAttemptStore attemptStore, CancellationToken cancellationToken)
    {
        if (transaction.AutoCharge?.WaitingReportedUtc is null)
        {
            return null;
        }

        var own = (await attemptStore.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transaction.ItemId, cancellationToken) ?? []).ToArray();

        return own.FirstOrDefault(attempt => attempt.IsOpen() || IsForgotten(attempt)) ??
            (await FindSharedOpenAsync(attemptStore, transaction.ItemId, cancellationToken)).FirstOrDefault();
    }

    private async Task<bool> HasOpenAttemptAsync(string sessionId, CancellationToken cancellationToken)
        => _serviceProvider.GetService<IPaymentAttemptStore>() is { } attemptStore &&
            (await attemptStore.GetBySessionAsync(sessionId, cancellationToken) ?? []).Any(attempt => attempt.IsOpen());

    private async Task<PaymentAttempt> FindInFlightAsync(string transactionId, CancellationToken cancellationToken)
        => _serviceProvider.GetService<IPaymentsInFlight>() is { } paymentsInFlight
            ? await paymentsInFlight.FindAsync(transactionId, cancellationToken)
            : null;

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> RecordChargeOutcomeAsync(string transactionId, string paymentAttemptId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(paymentAttemptId) ||
            _serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore ||
            await attemptStore.FindByIdAsync(paymentAttemptId, cancellationToken) is not { } attempt)
        {
            return new TransactionCommandResult().Fail(S["The payment could not be found."]);
        }

        return await RecordOutcomeAsync(transactionId, attempt, cancellationToken);
    }

    private async Task<TransactionCommandResult> RecordOutcomeAsync(string transactionId, PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        var result = new TransactionCommandResult
        {
            Transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken),
        };

        if (result.Transaction is null)
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        if (attempt.IsOpen())
        {
            result.ChargeStatus = SavedPaymentMethodChargeStatus.Pending;
            result.InFlightAttempt = attempt;

            return result;
        }

        if (attempt.State is PaymentAttemptState.Succeeded or PaymentAttemptState.Returned)
        {
            // The checkout recorded it when it cleared. A conflict may have kept it from being saved, so it is applied here
            // when it is missing; a payment already applied is never applied again.
            if (attempt.State == PaymentAttemptState.Succeeded &&
                _serviceProvider.GetService<ITransactionSettlementService>() is { } settlement &&
                !SharedPaymentAttempts.PaysSeveralTransactions(attempt) &&
                TransactionStateMachine.CanRecordPayment(result.Transaction) &&
                await settlement.ApplyAsync(result.Transaction, [attempt], attempt.SessionId, cancellationToken))
            {
                await _session.SaveChangesAsync(cancellationToken);
            }

            result.ChargeStatus = SavedPaymentMethodChargeStatus.Succeeded;
            result.Transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken) ?? result.Transaction;

            return result;
        }

        var recorded = await RecordChargeFailureAsync(
            transactionId,
            result.Transaction.AutoCollection?.PaymentMethodDescription ?? S["the saved payment method"].Value,
            SavedPaymentMethodChargeStatus.Declined,
            attempt.FailureReason,
            attempt.ItemId,
            attempt.ExpectedAmount + attempt.ExpectedTaxAmount,
            cancellationToken);

        recorded.FailureKind = attempt.FailureKind;

        return recorded;
    }

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> ConfirmPaymentNotTakenAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        var result = new TransactionCommandResult();

        if (string.IsNullOrEmpty(transactionId) ||
            await _transactionManager.FindByIdAsync(transactionId, cancellationToken) is not { } transaction)
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        result.Transaction = transaction;

        PaymentAttempt attempt;

        var isForgotten = false;
        var closed = false;

        // The lock a charge is made under, so a payment is never closed while its charge is being sent.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(ChargeLockPrefix + transactionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return result.Fail(S["This transaction is already being charged. Try again in a moment."]);
        }

        await using (locker)
        {
            if (_serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore ||
                _serviceProvider.GetService<ICheckoutEngine>() is not { } checkoutEngine)
            {
                return result.Fail(S["No payment of this transaction is waiting for the payment provider."]);
            }

            attempt = await FindInFlightAsync(transactionId, cancellationToken);

            var isBlocking = attempt is null;

            attempt ??= await FindBlockingAsync(transaction, attemptStore, cancellationToken);

            if (attempt is null)
            {
                return result.Fail(S["No payment of this transaction is waiting for the payment provider."]);
            }

            if (_clock.UtcNow - (attempt.AskedUtc ?? attempt.CreatedUtc) < NotTakenAfter)
            {
                return result.Fail(S["The payment provider was asked for this payment less than two hours ago, and may not show it yet. A scheduled charge is asked for again every hour during the first day. Check the provider's dashboard later, then close the payment."]);
            }

            // The provider may know by now.
            await checkoutEngine.TryCompleteAsync(attempt.SessionId, cancellationToken);

            if (isBlocking && attempt.IsOpen())
            {
                await checkoutEngine.CloseUnpaidAsync(attempt.SessionId, "Closed as not taken.", cancellationToken);
            }

            // Read again from the database: the sweep or a webhook may have recorded the payment since this scope read it.
            attempt = await attemptStore.ReloadAsync(attempt.ItemId, cancellationToken) ?? attempt;

            if (attempt.State is PaymentAttemptState.Succeeded or PaymentAttemptState.Returned)
            {
                result.Transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken) ?? transaction;

                return result.Fail(S["The payment provider says this payment was taken, so it was recorded instead."]);
            }

            isForgotten = IsForgotten(attempt);

            // The provider's word comes before a person's. Only a payment it can't be asked about is closed on theirs.
            if (isBlocking && (attempt.IsOpen() || isForgotten) && await AskProviderAsync(attempt, cancellationToken) is { } answer)
            {
                if (isForgotten && answer.Status == PaymentStatus.Succeeded)
                {
                    try
                    {
                        await RecoverAsync(attempt, answer, attemptStore, cancellationToken);
                    }
                    catch (ConcurrencyException)
                    {
                        return result.Fail(S["This payment was changed meanwhile. Reload the page and try again."]);
                    }

                    if (attempt.State == PaymentAttemptState.Succeeded)
                    {
                        result.Transaction = (await RecordOutcomeAsync(transactionId, attempt, cancellationToken)).Transaction ?? transaction;

                        return result.Fail(S["The payment provider says this payment was taken, so it was recorded instead."]);
                    }
                }

                // One the payer opened was just asked to be closed, and the provider wouldn't.
                if (answer.Status is PaymentStatus.Succeeded or PaymentStatus.Processing || (attempt.IsOpen() && answer.Status != PaymentStatus.Failed))
                {
                    attempt.ProviderReference = isForgotten ? null : attempt.ProviderReference;

                    return result.Fail(S["The payment provider has this payment and says it was paid, or still can be, so it can't be closed as not taken. It is recorded when it clears. If nobody is paying it any more, cancel it in the provider's dashboard first."]);
                }
            }

            if (attempt.IsOpen() || isForgotten)
            {
                if (!isBlocking && !attempt.IsUnanswered)
                {
                    return result.Fail(S["The payment provider has this payment and is still processing it, so it can't be closed. It is recorded when it clears or fails."]);
                }

                // The payer is told this reason, so who confirmed it is only on the transaction.
                attempt.State = PaymentAttemptState.Failed;
                attempt.IsUnanswered = false;
                attempt.FailureKind = PaymentFailureKinds.Retryable;
                attempt.FailureReason = S["The payment provider never answered, and no money was found to be taken."].Value;

                // The note on the transaction is a second save. Who it was is logged first, so it is known whatever becomes of
                // that one; on the attempt it would be exported with the ledger.
                _logger.LogWarning("User '{UserId}' is closing payment attempt '{AttemptId}' of transaction '{TransactionId}' as not taken.", CurrentUserId().SanitizeLogValue(), attempt.ItemId, transaction.ItemId);

                try
                {
                    await attemptStore.UpdateAsync(attempt, cancellationToken);
                    await _session.SaveChangesAsync(cancellationToken);
                }
                catch (ConcurrencyException)
                {
                    return result.Fail(S["This payment was changed meanwhile. Reload the page and try again."]);
                }

                closed = true;

                // Its checkout ends with it.
                await EndCheckoutAsync(checkoutEngine, attempt.SessionId, cancellationToken);
            }
        }

        if (closed)
        {
            await RecordNotTakenAsync(transaction, attempt, cancellationToken);
        }

        // Outside the charge lock, which a scheduled charge takes while it holds its own. A charge an earlier version forgot was
        // recorded as not taken by that version.
        if (attempt.IsOffSession && !isForgotten && _serviceProvider.GetService<ISavedPaymentMethodChargeService>() is { } charges)
        {
            await charges.ResolveAsync(transactionId, attempt.ItemId, cancellationToken);
        }

        result.Transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken) ?? transaction;

        return result;
    }

    // Says on the transaction, which only staff read, who closed a payment as not taken.
    private async Task RecordNotTakenAsync(Transaction closedOn, PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        var recorded = await ExecuteAsync(closedOn.ItemId, async (transaction, result) =>
        {
            var amount = attempt.ExpectedAmount + attempt.ExpectedTaxAmount;
            var note = new TransactionEvent
            {
                Id = IdGenerator.GenerateId(),
                CreatedUtc = _clock.UtcNow,
                Type = TransactionEventType.Note,
                PaymentAttemptId = attempt.ItemId,
                Message = S["The payment of {0} {1} was closed as not taken, after no money was found at the payment provider.", CurrencyScale.Format(amount, attempt.Currency), attempt.Currency].Value,
            };

            await SetActorAsync(note);

            transaction.Events.Add(note);
            transaction.UpdatedUtc = note.CreatedUtc;
            result.Event = note;

            return NoFollowUp;
        }, saveOnFailure: false, save: true, cancellationToken);

        if (!recorded.Succeeded)
        {
            _logger.LogWarning("User '{UserId}' closed payment attempt '{AttemptId}' as not taken, but that couldn't be noted on transaction '{TransactionId}': {Errors}", CurrentUserId().SanitizeLogValue(), attempt.ItemId, closedOn.ItemId, string.Join(" ", recorded.Errors));
        }
    }

    /// <inheritdoc/>
    public async Task<TransactionCommandResult> RecordPaymentReturnAsync(string transactionId, string paymentAttemptId, string reasonCode, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(paymentAttemptId);

        TransactionEvent payment = null;

        var commandResult = await ExecuteAsync(transactionId, async (transaction, result) =>
        {
            payment = transaction.Events.FirstOrDefault(evt =>
                evt.Type == TransactionEventType.PaymentRecorded &&
                string.Equals(evt.PaymentAttemptId, paymentAttemptId, StringComparison.Ordinal));

            if (payment is null)
            {
                // It never got as far as this transaction, and never will now, so nothing has to be taken back.
                return null;
            }

            if (string.IsNullOrEmpty(payment.Id))
            {
                payment.Id = IdGenerator.GenerateId();
            }

            // Taken back once. An entry whose handlers were not all told is told again.
            var existing = transaction.Events.FirstOrDefault(evt => string.Equals(evt.ReversesEventId, payment.Id, StringComparison.Ordinal));

            if (existing is not null)
            {
                result.Event = existing;

                return existing.IsAnnouncementPending ? NoFollowUp : null;
            }

            var formatted = $"{CurrencyScale.Format(payment.Amount ?? 0m, transaction.Currency)} {transaction.Currency}";
            var trimmedReason = Trim(reason) ?? S["The payer's bank returned the payment."].Value;
            var code = Trim(reasonCode);
            var refunded = SharedPaymentAttempts.GetRecordedRefunds(transaction, paymentAttemptId);
            var reopens = transaction.Status is not (TransactionStatus.Canceled or TransactionStatus.Refunded or TransactionStatus.Abandoned);

            var message = code is null
                ? S["The payment of {0} was returned by the payer's bank after it had cleared. Reason: {1}", formatted, trimmedReason].Value
                : S["The payment of {0} was returned by the payer's bank after it had cleared. Reason: {1} ({2})", formatted, trimmedReason, code].Value;

            if (!reopens)
            {
                message += S[" The transaction was closed before, so it is not collected again."].Value;
            }

            if (refunded > 0m)
            {
                var refundedText = $"{CurrencyScale.Format(refunded, transaction.Currency)} {transaction.Currency}";

                message += reopens
                    ? S[" {0} of it had been refunded, so the payer got that back twice; it is owed again with the rest.", refundedText].Value
                    : S[" {0} of it had been refunded, so the payer got that back twice.", refundedText].Value;
            }

            // The whole payment is taken back whatever was refunded: the refund stays as it was made, and what it gave back
            // is owed again because the bank gave it back a second time.
            var reversal = TransactionReversal.Apply(
                transaction,
                payment,
                trimmedReason,
                message,
                owed => S["The transaction owes {0} again, so it is no longer settled.", owed].Value,
                _clock.UtcNow);

            reversal.PaymentAttemptId = paymentAttemptId;
            reversal.Reference = code;
            reversal.IsAnnouncementPending = true;

            result.Event = reversal;

            return NoFollowUp;
        }, saveOnFailure: false, save: true, cancellationToken, throwOnConflict: true);

        if (commandResult.Succeeded && commandResult.Event is { IsAnnouncementPending: true } returned)
        {
            await AnnounceReturnAsync(commandResult, returned, payment, cancellationToken);
        }

        return commandResult;
    }

    // Tells the handlers of a returned payment, then notes that they were told. One that fails doesn't keep the others from
    // hearing of it, and is not only logged: a person sees it among the payment issues. A conflict is thrown, so the return
    // is posted again.
    private async Task AnnounceReturnAsync(TransactionCommandResult commandResult, TransactionEvent reversal, TransactionEvent payment, CancellationToken cancellationToken)
    {
        var transaction = commandResult.Transaction;
        var failures = new List<string>();

        foreach (var handler in _serviceProvider.GetServices<ITransactionEventHandler>())
        {
            try
            {
                await handler.ReversedAsync(transaction, reversal, payment, cancellationToken);
                await handler.PaymentReturnedAsync(transaction, reversal, payment, cancellationToken);
            }
            catch (Exception ex) when (ex is not ConcurrencyException and not OperationCanceledException)
            {
                _logger.LogError(ex, "The transaction event handler '{Handler}' failed when a payment of transaction '{TransactionId}' was returned; the change itself stays saved.", handler.GetType().Name, transaction.ItemId);
                failures.Add(handler.GetType().Name);
            }
        }

        if (failures.Count > 0 && _serviceProvider.GetService<IPaymentIssueRecorder>() is { } recorder)
        {
            await recorder.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.PaymentReturned,
                Message = S["The return of a payment was recorded on {0}, but not everything that follows it was done. Check what depends on it, such as its invoice.", transaction.Title].Value,
                Error = string.Join(", ", failures),
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = transaction.ItemId,
                Amount = reversal.Amount,
                Currency = transaction.Currency,
                CreatedUtc = _clock.UtcNow,
            }, cancellationToken);
        }

        var told = await ExecuteAsync(transaction.ItemId, (current, _) =>
        {
            if (current.Events.FirstOrDefault(evt => string.Equals(evt.Id, reversal.Id, StringComparison.Ordinal)) is { } entry)
            {
                entry.IsAnnouncementPending = false;
            }

            return Task.FromResult<Func<Task>>(null);
        }, saveOnFailure: false, save: true, cancellationToken, throwOnConflict: true);

        commandResult.Transaction = told.Transaction ?? transaction;
    }

    // A follow-up that does nothing: the command changed something that must be saved, but has nothing to raise.
    private static Task NoFollowUp()
        => Task.CompletedTask;

    // The charge went through, or is settling. The checkout recorded the payment on the transaction and committed it, so
    // the transaction is read again rather than returned as it was before the charge.
    private async Task<TransactionCommandResult> ChargedAsync(
        TransactionCommandResult result,
        string transactionId,
        bool completed,
        string chargedId,
        ISavedPaymentMethodStore paymentMethods,
        CancellationToken cancellationToken)
    {
        result.ChargeStatus = completed
            ? SavedPaymentMethodChargeStatus.Succeeded
            : SavedPaymentMethodChargeStatus.Pending;

        result.Transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken) ?? result.Transaction;
        result.Event = completed
            ? result.Transaction.Events.LastOrDefault(evt => evt.Type == TransactionEventType.PaymentRecorded)
            : null;
        result.InFlightAttempt = completed
            ? null
            : await FindInFlightAsync(transactionId, cancellationToken);

        if (completed && !string.IsNullOrEmpty(chargedId))
        {
            await paymentMethods.MarkChargedAsync(chargedId, _clock.UtcNow, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    private async Task<PaymentAttempt> FindLastAttemptAsync(string sessionId, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore)
        {
            return null;
        }

        return (await attemptStore.GetBySessionAsync(sessionId, cancellationToken))
            .OrderByDescending(attempt => attempt.CreatedUtc)
            .FirstOrDefault();
    }

    // Records the charge that was not taken on the timeline, once per attempt, through the command lock like every other
    // change, and reports what happened so the caller can fall back, for example to sending the invoice. The amount is
    // given for a charge that failed later than it was made, when the balance may have changed since.
    private async Task<TransactionCommandResult> RecordChargeFailureAsync(
        string transactionId,
        string paymentMethodName,
        SavedPaymentMethodChargeStatus status,
        string reason,
        string attemptId,
        decimal? amount,
        CancellationToken cancellationToken)
    {
        var recorded = await ExecuteAsync(transactionId, async (transaction, commandResult) =>
        {
            if (!string.IsNullOrEmpty(attemptId) &&
                transaction.Events.FirstOrDefault(evt => evt.Type == TransactionEventType.PaymentFailed && string.Equals(evt.PaymentAttemptId, attemptId, StringComparison.Ordinal)) is { } known)
            {
                commandResult.Event = known;

                return null;
            }

            var chargedAmount = amount ?? transaction.OutstandingAmount;
            var formatted = $"{CurrencyScale.Format(chargedAmount, transaction.Currency)} {transaction.Currency}";
            var trimmedReason = Trim(reason);

            var message = status switch
            {
                SavedPaymentMethodChargeStatus.RequiresAuthentication => S["A charge of {0} to {1} was not taken, because the payer's bank asked them to approve it.", formatted, paymentMethodName].Value,
                SavedPaymentMethodChargeStatus.Failed => S["A charge of {0} to {1} could not be made.", formatted, paymentMethodName].Value,
                _ when amount.HasValue => S["A payment of {0} from {1} was being processed and didn't go through.", formatted, paymentMethodName].Value,
                _ => S["A charge of {0} to {1} was declined.", formatted, paymentMethodName].Value,
            };

            var failed = new TransactionEvent
            {
                Id = IdGenerator.GenerateId(),
                CreatedUtc = _clock.UtcNow,
                Type = TransactionEventType.PaymentFailed,
                Amount = chargedAmount,
                Method = TransactionsConstants.SettlementMethods.Online,
                Reason = trimmedReason,
                PaymentAttemptId = attemptId,
                Message = trimmedReason is null
                    ? message
                    : S["{0} reason: {1}", message, trimmedReason].Value,
            };

            await SetActorAsync(failed);

            transaction.Events.Add(failed);
            transaction.UpdatedUtc = failed.CreatedUtc;
            commandResult.Event = failed;

            return NoFollowUp;
        }, saveOnFailure: false, save: true, cancellationToken);

        recorded.ChargeStatus = status;

        return recorded.Fail(status switch
        {
            SavedPaymentMethodChargeStatus.RequiresAuthentication => S["The payer's bank asked them to approve this payment, so they have to pay it themselves."].Value,
            SavedPaymentMethodChargeStatus.Failed => S["The saved payment method could not be charged right now. Try again later."].Value,
            _ => S["The saved payment method was declined."].Value,
        });
    }

    // Whether the payer's customer credit can change at all: the Store Credit feature keeps it, and the payer can hold it.
    // Checked before anything is saved, so a command that needs credit is refused at once instead of leaving a waiting
    // change that can only fail.
    private bool CanKeepCredit(Transaction transaction, TransactionCommandResult result)
    {
        var credit = _serviceProvider.GetService<ICustomerCreditService>();

        if (credit is null)
        {
            result.Fail(S["Customer credit is not available. Enable the 'Store credit' feature to use it."]);

            return false;
        }

        if (!credit.CanHold(transaction.GetPayer()))
        {
            result.Fail(S["This payer can't hold customer credit."]);

            return false;
        }

        return true;
    }

    // Makes the credit change a command's saved entry waits for, and tells the caller what came of it.
    private async Task CompleteCreditAsync(TransactionCommandResult result, string transactionId, string entryId, CancellationToken cancellationToken)
    {
        var settlement = await _credit.SettleAsync(transactionId, cancellationToken);

        if (settlement.Transaction is not null)
        {
            result.Transaction = settlement.Transaction;
            result.Event = settlement.Transaction.Events.FirstOrDefault(entry => string.Equals(entry.Id, entryId, StringComparison.Ordinal)) ?? result.Event;
        }

        foreach (var (entry, reason) in settlement.TakenBack.Where(item => string.Equals(item.Entry.Id, entryId, StringComparison.Ordinal)))
        {
            // The credit was spent meanwhile: the payment was taken back, so the command did not pay anything.
            result.Fail(reason);
            result.Errors.Add(S["The payment was taken back, so nothing was paid with credit."].Value);
        }

        foreach (var (_, reason) in settlement.Failed.Where(item => string.Equals(item.Entry.Id, entryId, StringComparison.Ordinal)))
        {
            result.Warnings.Add(S["The customer's credit could not be changed, and a payment issue was recorded for it: {0}", reason].Value);
        }

        if (settlement.StillPending.Any(entry => string.Equals(entry.Id, entryId, StringComparison.Ordinal)) ||
            (settlement.Transaction?.Events.Any(entry => string.Equals(entry.Id, entryId, StringComparison.Ordinal) && entry.CreditState == TransactionCreditState.Pending) ?? false))
        {
            result.Warnings.Add(S["The customer's credit is busy, so it will be changed in a moment."].Value);
        }
    }

    // Runs one command under the transaction's lock. The command validates and changes the transaction, and returns a
    // follow-up (such as telling the payment handlers) that runs only once the change is saved, or null when it has
    // nothing to do after the save. A refused command returns null and is not saved, unless it asks to be.
    private async Task<TransactionCommandResult> ExecuteAsync(
        string transactionId,
        Func<Transaction, TransactionCommandResult, Task<Func<Task>>> command,
        bool saveOnFailure,
        bool save,
        CancellationToken cancellationToken,
        bool throwOnConflict = false)
    {
        var result = new TransactionCommandResult();

        if (string.IsNullOrEmpty(transactionId))
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        // An entry left waiting for its credit change by a process that stopped is completed before anything else.
        var settlement = await _credit.SettleAsync(transactionId, cancellationToken);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockPrefix + transactionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return result.Fail(S["This transaction is being changed by someone else. Try again in a moment."]);
        }

        await using var _ = locker;

        // The settlement lets go of the copy this scope read before, unless another command held the lock then.
        var transaction = settlement.Transaction is null
            ? await ReadFreshAsync(transactionId, cancellationToken)
            : await _transactionManager.FindByIdAsync(transactionId, cancellationToken);

        if (transaction is null)
        {
            return result.Fail(S["The transaction could not be found."]);
        }

        result.Transaction = transaction;

        var followUp = await command(transaction, result);

        if (!result.Succeeded && !(saveOnFailure && followUp is not null))
        {
            return result;
        }

        try
        {
            if (save)
            {
                await _transactionManager.UpdateAsync(transaction, data: null, cancellationToken);
            }

            // Saved before the lock is released, so a conflicting change made elsewhere is caught here rather than
            // silently overwritten when the request ends.
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            _logger.LogWarning("A concurrency conflict prevented a command on transaction '{TransactionId}'; another writer updated it first.", transaction.ItemId);

            if (throwOnConflict)
            {
                throw;
            }

            return result.Fail(S["This transaction was changed by someone else while you were working on it. Reload it and try again."]);
        }

        if (followUp is not null)
        {
            await followUp();
        }

        return result;
    }

    // Reads the transaction from the database. The session hands out the copy it already read, however old it is, so that one
    // is let go first.
    private async Task<Transaction> ReadFreshAsync(string transactionId, CancellationToken cancellationToken)
    {
        if (await _transactionManager.FindByIdAsync(transactionId, cancellationToken) is { } known)
        {
            _session.Detach(known, TransactionsConstants.CollectionName);
        }

        return await _transactionManager.FindByIdAsync(transactionId, cancellationToken);
    }

    // Resolved here rather than injected: a payment handler may itself start a payment through the checkout, and the
    // checkout is what applies payments, so injecting them would make the two depend on each other.
    private Task RaisePaymentRecordedAsync(Transaction transaction, TransactionEvent payment, CancellationToken cancellationToken)
        => _serviceProvider.GetServices<ITransactionPaymentHandler>().PaymentRecordedAsync(transaction, [payment], _logger, cancellationToken);

    // The confirmed payments made for the transaction that still have money to give back, newest first. They are found
    // both on the transaction's timeline (every payment applied online names its attempt) and by the attempts' own
    // reference, so a payment whose recording was interrupted is found too.
    private async Task<List<(PaymentAttempt Attempt, decimal Remaining, bool Shared, bool WaitsToBeSettled)>> GetRefundableAttemptsAsync(
        Transaction transaction,
        IPaymentAttemptStore attemptStore,
        IPaymentRefundStore refundStore,
        CancellationToken cancellationToken)
    {
        var attempts = new Dictionary<string, PaymentAttempt>(StringComparer.Ordinal);

        foreach (var attempt in await attemptStore.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transaction.ItemId, cancellationToken))
        {
            attempts.TryAdd(attempt.ItemId, attempt);
        }

        foreach (var attemptId in transaction.Events
            .Where(evt => evt.Type == TransactionEventType.PaymentRecorded && !string.IsNullOrEmpty(evt.PaymentAttemptId))
            .Select(evt => evt.PaymentAttemptId)
            .Distinct(StringComparer.Ordinal))
        {
            if (attempts.ContainsKey(attemptId))
            {
                continue;
            }

            var attempt = await attemptStore.FindByIdAsync(attemptId, cancellationToken);

            if (attempt is not null)
            {
                attempts[attempt.ItemId] = attempt;
            }
        }

        var refundable = new List<(PaymentAttempt Attempt, decimal Remaining, bool Shared, bool WaitsToBeSettled)>();

        foreach (var attempt in attempts.Values.OrderByDescending(attempt => attempt.CreatedUtc))
        {
            // Only a settled payment with a real gateway transaction can be refunded, and a promise to pay later
            // collected nothing to give back.
            if (attempt.State != PaymentAttemptState.Succeeded ||
                string.IsNullOrEmpty(attempt.TransactionId) ||
                _displayText.FindPaymentProvider(attempt.ProviderKey)?.Capabilities?.DefersPayment == true)
            {
                continue;
            }

            var refunds = (await refundStore.GetByOriginalTransactionAsync(attempt.TransactionId, cancellationToken)).ToArray();

            // A refund still in flight counts: ignoring it would refund the same money twice.
            var alreadyRefunded = refunds
                .Where(refund => refund.Status is not (RefundStatus.Failed or RefundStatus.Canceled))
                .Sum(refund => refund.RefundGrossAmount);

            var remaining = CurrencyScale.Round(attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount - alreadyRefunded, transaction.Currency);
            var shared = SharedPaymentAttempts.PaysSeveralTransactions(attempt);

            // A payment that settled several transactions has only this one's share to give back here: what was applied
            // to it, less what was already refunded for it, whether started from it (still in flight or finished) or
            // shared out to it from a refund of the whole payment.
            if (shared)
            {
                var forThis = refunds
                    .Where(refund => string.Equals(refund.ReferenceId, transaction.ItemId, StringComparison.Ordinal))
                    .ToArray();

                var forThisIds = forThis.Select(refund => refund.ItemId).ToHashSet(StringComparer.Ordinal);
                var refundedForThis = forThis
                    .Where(refund => refund.Status is not (RefundStatus.Failed or RefundStatus.Canceled))
                    .Sum(refund => refund.RefundGrossAmount) +
                    SharedPaymentAttempts.GetRecordedRefunds(transaction, attempt.ItemId, forThisIds);

                remaining = Math.Min(remaining, CurrencyScale.Round(SharedPaymentAttempts.GetAppliedAmount(transaction, attempt.ItemId) - refundedForThis, transaction.Currency));
            }

            if (remaining > 0m)
            {
                refundable.Add((attempt, remaining, shared, refunds.Any(refund => refund.Status == RefundStatus.PendingManualReview)));
            }
        }

        return refundable;
    }

    private string CurrentUserId()
        => _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task SetActorAsync(TransactionEvent transactionEvent)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var userId = CurrentUserId();

        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        transactionEvent.ActorId = userId;

        var owner = await _userService.GetUserByUniqueIdAsync(userId);

        transactionEvent.ActorName = owner is null
            ? user.Identity?.Name
            : await _displayNameProvider.GetAsync(owner);
    }

    private static string Trim(string value)
        => string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
}
