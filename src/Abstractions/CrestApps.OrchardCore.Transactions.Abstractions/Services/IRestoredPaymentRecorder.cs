using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Puts payments a gateway took after the moment a site was restored to back on the transactions they paid, so nothing
/// charges them again.
/// </summary>
public interface IRestoredPaymentRecorder
{
    /// <summary>
    /// Records the payment when the site doesn't know it and still has the transaction. It can be called more than once for
    /// the same payment.
    /// </summary>
    /// <param name="payment">The payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the site knows the payment now, and <see langword="false"/> when it was for something the site no longer has.</returns>
    Task<bool> RecordAsync(RestoredPayment payment, CancellationToken cancellationToken = default);
}
