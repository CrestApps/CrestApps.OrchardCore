using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Says that the scheduled charge of a transaction must not be made now, such as while the customer disputes what the
/// module that made it bills. Asked right before each charge of <see cref="ISavedPaymentMethodChargeService.ChargeAsync"/>.
/// A charge that is held waits as it is: nothing failed and no retry is used up. It is looked at again about every hour, and
/// made once nothing holds it. <see cref="ITransactionEventHandler.AutoChargeHeldAsync"/> tells of it once, for the module
/// that owns the debt to ask its customer to pay another way. A charge that was sent to the provider before and never
/// answered is still asked about, and repeated as the same payment, so that it is known what became of it. Register it with <c>TryAddEnumerable</c>; without any, every charge that is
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
