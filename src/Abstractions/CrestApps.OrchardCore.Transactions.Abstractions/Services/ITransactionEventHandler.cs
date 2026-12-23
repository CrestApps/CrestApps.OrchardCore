using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Reacts to the lifecycle of a <see cref="Transaction"/>: when it is created, when its status changes (with the
/// status it had before), when it is canceled, and when it becomes overdue. It is the one place for a module that keeps
/// its own state in step with a transaction, such as a registration that is unpaid, paid or refunded, to learn about
/// every change, however it happened: a payment, a refund, an administrator canceling it, an installment charge
/// failing, or the due date passing.
/// </summary>
/// <remarks>
/// Handlers run after the change is saved. A handler that fails is logged and does not undo the change or stop the
/// other handlers. Derive from <see cref="TransactionEventHandlerBase"/> to implement only the events you need.
/// </remarks>
public interface ITransactionEventHandler
{
    /// <summary>
    /// Called after a transaction was created.
    /// </summary>
    /// <param name="transaction">The transaction, as saved.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task CreatedAsync(Transaction transaction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called after a save changed the status of a transaction. It is raised once per save that changes the status, and
    /// never for a save that leaves the status as it was.
    /// </summary>
    /// <param name="transaction">The transaction, as saved with its new status.</param>
    /// <param name="previous">The status the transaction had before the save.</param>
    /// <param name="current">The status the transaction has now.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task StatusChangedAsync(Transaction transaction, TransactionStatus previous, TransactionStatus current, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called after a transaction was canceled, right after <see cref="StatusChangedAsync"/> reported the change to
    /// <see cref="TransactionStatus.Canceled"/>.
    /// </summary>
    /// <param name="transaction">The canceled transaction, as saved.</param>
    /// <param name="reason">The reason given for canceling it, or <see langword="null"/> when none was given.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task CanceledAsync(Transaction transaction, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called once per transaction, by the reminder sweep, the first time it finds the transaction unpaid after the day
    /// it was due. <see cref="Transaction.BecameOverdueUtc"/> records that it was raised.
    /// </summary>
    /// <param name="transaction">The overdue transaction, as saved.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task BecameOverdueAsync(Transaction transaction, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called once per refund after money was given back on a transaction and the refund was recorded on its timeline.
    /// A refund of everything paid is also reported by <see cref="StatusChangedAsync"/> as the change to
    /// <see cref="TransactionStatus.Refunded"/>.
    /// </summary>
    /// <param name="transaction">The transaction, as saved with the refund.</param>
    /// <param name="refund">The <see cref="TransactionEventType.Refunded"/> entry on its timeline, whose amount is what this transaction gave back.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>It does nothing by default, so a handler written before this event existed keeps compiling.</remarks>
    Task RefundedAsync(Transaction transaction, TransactionEvent refund, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once after an entry on the timeline (a payment recorded by hand, an adjustment, or a payment the payer's bank
    /// returned) was taken back with a reversing entry, so what it paid or took off is owed again. A system that mirrors the payments learns here that
    /// one was withdrawn.
    /// </summary>
    /// <param name="transaction">The transaction, as saved with the reversal.</param>
    /// <param name="reversal">The <see cref="TransactionEventType.Reversed"/> entry, with the reason and the amount taken back.</param>
    /// <param name="reversed">The entry that was taken back.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>It does nothing by default, so a handler written before this event existed keeps compiling.</remarks>
    Task ReversedAsync(Transaction transaction, TransactionEvent reversal, TransactionEvent reversed, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once after a payment that had cleared was returned by the payer's bank and its reversal was saved, so what
    /// it paid is owed again. <see cref="ReversedAsync"/> is called for the same reversal; this event is for what only a
    /// returned payment needs, such as telling the customer.
    /// </summary>
    /// <param name="transaction">The transaction, as saved with the reversal.</param>
    /// <param name="reversal">The <see cref="TransactionEventType.Reversed"/> entry, with the bank's reason and the amount taken back.</param>
    /// <param name="payment">The payment that was returned.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>It does nothing by default, so a handler written before this event existed keeps compiling.</remarks>
    Task PaymentReturnedAsync(Transaction transaction, TransactionEvent reversal, TransactionEvent payment, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once when <see cref="ISavedPaymentMethodChargeService"/> stops charging the owner's saved payment method
    /// and hands the transaction to its owner to pay: the retries ran out, or the card's bank asked the cardholder to
    /// approve the payment. The module that owns the debt sends its own notice here, such as the invoice with its pay link.
    /// </summary>
    /// <param name="transaction">The transaction, as saved without its scheduled charge.</param>
    /// <param name="reason">Why the last charge was not taken.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>It does nothing by default, so a handler written before this event existed keeps compiling.</remarks>
    Task AutoChargeAbandonedAsync(Transaction transaction, string reason, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when <see cref="ISavedPaymentMethodChargeService"/> charged the saved card and it was declined, and a retry
    /// is scheduled. The module that owns the debt records it and tells the customer when it is charged again. A charge
    /// that could not be made at all (the provider could not be reached) is tried again soon without this event.
    /// </summary>
    /// <param name="transaction">The transaction, as saved with its next charge (<see cref="Transaction.AutoCharge"/>).</param>
    /// <param name="reason">Why the charge was declined.</param>
    /// <param name="nextAttemptUtc">When the card is charged again, in UTC.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>It does nothing by default, so a handler written before this event existed keeps compiling.</remarks>
    Task AutoChargeDeclinedAsync(Transaction transaction, string reason, DateTime nextAttemptUtc, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once when a charge fell due and another module has it wait (<see cref="ITransactionChargeHold"/>). It stays
    /// scheduled and is made once nothing holds it. The module that has it wait may ask the customer to pay meanwhile.
    /// </summary>
    /// <param name="transaction">The transaction, as saved with its charge.</param>
    /// <param name="reason">Why the charge waits.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>It does nothing by default, so a handler written before this event existed keeps compiling.</remarks>
    Task AutoChargeHeldAsync(Transaction transaction, string reason, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
