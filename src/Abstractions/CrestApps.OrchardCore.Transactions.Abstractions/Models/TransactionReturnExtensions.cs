namespace CrestApps.OrchardCore.Transactions.Models;

/// <summary>
/// Reads a returned payment from a transaction's timeline.
/// </summary>
public static class TransactionReturnExtensions
{
    /// <summary>
    /// Gets the entry of the last payment the payer's bank returned, while the balance it paid is still owed, or
    /// <see langword="null"/>: nothing was returned, or the balance was paid again since. Its
    /// <see cref="TransactionEvent.Amount"/> is what was returned, and <see cref="TransactionEvent.Reason"/> why.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    public static TransactionEvent GetReturnedPayment(this Transaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        return transaction.OutstandingAmount > 0m
            ? transaction.Events.LastOrDefault(evt => evt.Type == TransactionEventType.Reversed && !string.IsNullOrEmpty(evt.PaymentAttemptId))
            : null;
    }
}
