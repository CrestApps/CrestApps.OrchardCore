using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Says that the scheduled charge of a transaction must not be made now, such as while the customer disputes what the
/// module that made it bills. Asked right before each charge of <see cref="ISavedPaymentMethodChargeService.ChargeAsync"/>.
/// A charge that is held waits as it is: nothing failed, no retry is used up and nobody is told. It is looked at again about
/// every hour, and made once nothing holds it. Register it with <c>TryAddEnumerable</c>; without any, every charge that is
/// due is made.
/// </summary>
public interface ITransactionChargeHold
{
    /// <summary>
    /// Tells why a transaction must not be charged now. It only reads: the transaction is locked for its charge.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why, for the person who asked for the charge, or <see langword="null"/> when it may be charged.</returns>
    Task<string> GetReasonAsync(Transaction transaction, CancellationToken cancellationToken = default);
}
