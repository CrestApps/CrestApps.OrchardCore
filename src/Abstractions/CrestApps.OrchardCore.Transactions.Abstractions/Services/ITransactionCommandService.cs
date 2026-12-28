using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The actions staff take on a <see cref="Transaction"/>: record an offline payment, mark it paid, cancel it, lower what
/// is owed, send its invoice, refund it, and charge it to a card its owner kept. The Commerce console uses it, so a module that offers the same actions on
/// its own screens gets the same timeline entries, receipts and handler calls
/// (<see cref="ITransactionPaymentHandler"/>, <see cref="IPaymentRefundHandler"/> and <see cref="ITransactionEventHandler"/>).
/// </summary>
/// <remarks>
/// Each command takes a lock on the transaction, loads it, checks that the transaction accepts the command in its
/// current state, and saves it, so two commands on the same transaction never overwrite each other. A refused command
/// returns its reasons in <see cref="TransactionCommandResult.Errors"/> rather than throwing. The service does not check
/// permissions: the caller decides who may run a command. The timeline records the signed-in user, when there is one,
/// as the actor.
/// </remarks>
public interface ITransactionCommandService
{
    /// <summary>
    /// Records money received outside the site, such as cash or a check, against the transaction. An amount above what
    /// is still owed records only what is owed. The transaction becomes paid once nothing is owed, and the payment
    /// handlers are told about the payment.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="amount">The amount received, in the transaction's currency. It must be greater than zero.</param>
    /// <param name="reference">An optional reference for the payment, such as a check number.</param>
    /// <param name="note">An optional note recorded with the payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> RecordOfflinePaymentAsync(string transactionId, decimal amount, string reference, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records money received outside the site against the transaction, with how and when it was received. An amount
    /// above what is still owed records only what is owed, and the rest is returned in
    /// <see cref="TransactionCommandResult.UnappliedAmount"/>. The transaction becomes paid once nothing is owed, and
    /// the payment handlers are told about the payment.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="request">The payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> RecordPaymentAsync(string transactionId, TransactionPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pays toward the transaction with its payer's customer credit (<c>ICustomerCreditService</c>, the Customers Store
    /// Credit feature): spends <paramref name="amount"/>, or what is still owed when that is less, from the credit and
    /// records it as a payment, so the receipts and the payment handlers see it like any other. It is refused when the
    /// credit is less than the amount, the payer can't hold credit, or the feature is off. Taking the payment back gives
    /// the credit back.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="amount">The amount of credit to apply, in the transaction's currency. It must be greater than zero.</param>
    /// <param name="note">An optional note recorded with the payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> ApplyCreditAsync(string transactionId, decimal amount, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Completes the customer credit changes a transaction's timeline entries are waiting for: each entry is saved first,
    /// as the intent, and its credit change is made after it, keyed by the entry's id so it is made once. A process that
    /// stopped between the two left the entry waiting; every command completes such entries before it runs, and the
    /// reminder sweep calls this for the transactions that have any. A spend that finds too little credit takes its
    /// payment back with a reversing entry; a change that cannot be made is recorded as a payment issue.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> ReconcileCreditAsync(string transactionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Settles whatever is still owed on the transaction as paid offline, and tells the payment handlers about that
    /// payment.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="note">An optional note recorded with the payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> MarkPaidAsync(string transactionId, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels the transaction so nothing more is collected for it. A transaction that was already paid is refunded
    /// instead.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="reason">An optional reason, recorded on the timeline and passed to
    /// <see cref="ITransactionEventHandler.CanceledAsync"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> CancelAsync(string transactionId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels the transaction only when nothing was paid toward it, decided under the transaction's lock, so a payment
    /// recorded a moment earlier is never canceled along with it: then the command is refused. A document that voids
    /// the debt it posted, such as an invoice, uses it. A transaction already canceled is left as it is and reported as
    /// canceled, so repeating the command is safe.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="reason">An optional reason, recorded on the timeline.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> CancelUnpaidAsync(string transactionId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lowers what is owed on the transaction without money being received: adds <paramref name="amount"/> to
    /// <see cref="Transaction.AmountAdjusted"/> and records a <see cref="TransactionEventType.Adjusted"/> event. An
    /// adjustment can never be more than what is still owed. A transaction that owes nothing after it is settled and is
    /// never reminded again. Adjustments show on the invoice and on the receipts.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="amount">The amount to take off, in the transaction's currency. It must be greater than zero.</param>
    /// <param name="kind">Why the amount is taken off.</param>
    /// <param name="reason">An optional reason recorded with the adjustment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> AdjustAsync(string transactionId, decimal amount, TransactionAdjustmentKind kind, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lowers what is owed on the transaction without money being received, for a document such as a credit note. It
    /// does what <see cref="AdjustAsync(string, decimal, TransactionAdjustmentKind, string, CancellationToken)"/> does,
    /// names the document on the timeline, and records nothing when an adjustment for the same document is already
    /// there.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="request">The adjustment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> AdjustAsync(string transactionId, TransactionAdjustmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes back a payment recorded by hand, or an adjustment, that should not have been recorded. The entry stays on
    /// the timeline; an entry that reverses it is added, its amount is owed again, and a transaction that was settled
    /// by it is collectable again. A payment taken online is not reversed this way: it is refunded.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="eventId">The identifier of the timeline entry to take back.</param>
    /// <param name="reason">Why it is taken back.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> ReverseAsync(string transactionId, string eventId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends the owner the transaction's invoice now: issues its invoice number when it has none, and sends an
    /// "Invoice INV-1001" notice with the link that pays it. The notice counts as the first notice, so the reminder
    /// sweep waits the reminder interval before it sends one. Needs the Transaction Reminders feature.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> SendInvoiceAsync(string transactionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives money paid online for the transaction back: finds the confirmed payments made for it and refunds them
    /// through the checkout refund service, newest first, until <paramref name="amount"/> is refunded. The refund
    /// handlers then record each refund on the transaction. Needs the Checkout feature. A refund that fails stops there,
    /// and one that would reach a payment with a refund waiting to be settled by hand gives back nothing: an amount never
    /// goes to an older payment instead.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="amount">The amount to refund, including tax, or <see langword="null"/> to refund everything that can
    /// still be refunded.</param>
    /// <param name="reason">An optional reason passed on to each refund.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> RefundAsync(string transactionId, decimal? amount, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether <see cref="RefundAsync"/> would start a refund of <paramref name="amount"/> now, without moving money
    /// or changing anything, such as to show where a refund would go before it is made.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="amount">The amount to refund, including tax, or <see langword="null"/> for everything that can still be
    /// refunded.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A result that succeeded, or the errors <see cref="RefundAsync"/> would refuse the refund with. The payment
    /// provider isn't asked, so it can still decline a refund this accepts.</returns>
    /// <remarks>By default nothing is known against the refund.</remarks>
    Task<TransactionCommandResult> CheckRefundAsync(string transactionId, decimal? amount, CancellationToken cancellationToken = default)
        => Task.FromResult(new TransactionCommandResult());

    /// <summary>
    /// Charges what is still owed on the transaction to a payment method its owner kept, without the owner present, for
    /// example to renew a subscription charged to the card on file. The charge runs through the checkout like any other
    /// payment, so a payment that goes through is recorded on the transaction, receipted and reported to the payment and
    /// lifecycle handlers exactly as a checkout payment is. A charge that is not taken is recorded on the timeline as a
    /// <see cref="TransactionEventType.PaymentFailed"/> event, and <see cref="TransactionCommandResult.ChargeStatus"/>
    /// tells the caller what to do next: for example, send the invoice when the card was declined or needs the
    /// cardholder to approve the payment. Needs the Checkout feature and a payment provider that can charge saved
    /// payment methods.
    /// </summary>
    /// <remarks>
    /// The payment method must belong to the transaction's owner (<c>ISavedPaymentMethodStore</c> in the checkout
    /// abstractions lists an owner's payment methods). A charge already handed to the provider for this transaction is
    /// finished rather than repeated, so calling the command again never charges the owner twice. Only server code may
    /// call it: it spends a card without its owner present.
    /// </remarks>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="savedPaymentMethodId">The identifier of the owner's kept payment method to charge.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> ChargeSavedPaymentMethodAsync(string transactionId, string savedPaymentMethodId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Charges what a transaction owes to the card a checkout kept, such as the card an installment plan's first payment or
    /// a booking's deposit was paid with, as <see cref="ChargeSavedPaymentMethodAsync"/> charges a saved card: one charge
    /// at a time, a charge already handed to the provider finished rather than repeated, and money a charge took but did
    /// not record applied first. The checkout must belong to the transaction's owner (or be a guest's for a guest's
    /// transaction). Only server code that recorded the checkout itself calls it.
    /// </summary>
    /// <param name="transactionId">The transaction to charge.</param>
    /// <param name="sourceSessionId">The checkout that kept the card.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> ChargeKeptPaymentMethodAsync(string transactionId, string sourceSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pauses or resumes the scheduled reminders of a transaction, and notes it on its timeline. A paused transaction
    /// gets no reminder from the sweep until it is resumed; the reminders sent by hand still go.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="paused">Whether its reminders are paused.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> SetRemindersPausedAsync(string transactionId, bool paused, CancellationToken cancellationToken = default);

    /// <summary>
    /// Posts the return of an online payment: a payment that had cleared and was then given back to the payer by their
    /// bank. The payment's entry is taken back with one reversing entry, so what it paid is owed again and a transaction
    /// it had settled is collectable again. Posting the same return again changes nothing. Money already refunded for the
    /// payment stays refunded. A transaction that was canceled or refunded in full is not reopened; the result says so in
    /// its <see cref="TransactionCommandResult.Warnings"/>.
    /// </summary>
    /// <param name="transactionId">The transaction the payment, or a share of it, was recorded on.</param>
    /// <param name="paymentAttemptId">The payment attempt that was returned.</param>
    /// <param name="reasonCode">The code of the return, such as <c>R01</c>, when there is one.</param>
    /// <param name="reason">Why it was returned, in the provider's words.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>
    /// Provider modules report a return through the checkout's <c>IPaymentResolutionService</c>, which records it on the
    /// payment and then calls this. A <c>ConcurrencyException</c> is thrown, not turned into an error, so the provider's
    /// notice is delivered again.
    /// </remarks>
    Task<TransactionCommandResult> RecordPaymentReturnAsync(string transactionId, string paymentAttemptId, string reasonCode, string reason, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This transaction command service does not record returned payments.");

    /// <summary>
    /// Closes a payment whose outcome the provider never gave, after a person looked it up at the provider and found that
    /// no money was taken, so the transaction can be paid again. The provider is asked once more first: a payment it knows
    /// is recorded instead. A payment the provider is still settling can't be closed.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> ConfirmPaymentNotTakenAsync(string transactionId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This transaction command service does not close payments.");

    /// <summary>
    /// Records on the timeline what came of a charge of a saved payment method that was in flight, once, and says how it
    /// ended in <see cref="TransactionCommandResult.ChargeStatus"/>:
    /// <see cref="SavedPaymentMethodChargeStatus.Pending"/> while it still is. It charges nothing.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="paymentAttemptId">The payment attempt that was in flight.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<TransactionCommandResult> RecordChargeOutcomeAsync(string transactionId, string paymentAttemptId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This transaction command service does not follow charges in flight.");

    /// <summary>
    /// Finds out what became of a charge of a saved payment method that is in flight, without ever starting another: the
    /// provider is asked about it, and one it never answered is repeated with its own idempotency key while the provider
    /// remembers that. For a balance that must not be charged anew, whose earlier charge may have taken the money.
    /// </summary>
    /// <param name="transactionId">The transaction identifier.</param>
    /// <param name="paymentAttemptId">The payment attempt in flight.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How it ended, in <see cref="TransactionCommandResult.ChargeStatus"/>;
    /// <see cref="SavedPaymentMethodChargeStatus.Pending"/> while nobody knows.</returns>
    /// <remarks>By default it only reads what is recorded of it, as <see cref="RecordChargeOutcomeAsync"/> does.</remarks>
    Task<TransactionCommandResult> FinishChargeAsync(string transactionId, string paymentAttemptId, CancellationToken cancellationToken = default)
        => RecordChargeOutcomeAsync(transactionId, paymentAttemptId, cancellationToken);
}
