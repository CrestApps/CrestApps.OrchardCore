using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Closing a payment that a person found was never taken.
/// </summary>
public sealed partial class DefaultTransactionCommandService
{
    // After a payment the payer made failed, the engine leaves the checkout open for another one, and it leaves a checkout that
    // is busy for later. This payment was closed for good, so its checkout is too, and its old page can't start another payment
    // of the same debt.
    private async Task EndCheckoutAsync(ICheckoutEngine checkoutEngine, string sessionId, CancellationToken cancellationToken)
    {
        var result = await checkoutEngine.TryCompleteAsync(sessionId, cancellationToken);

        if (result?.Status is not (CheckoutCompletionStatus.Blocked or CheckoutCompletionStatus.Pending))
        {
            return;
        }

        result = await checkoutEngine.CloseUnpaidAsync(sessionId, "Closed as not taken.", cancellationToken);

        if (result?.Status == CheckoutCompletionStatus.Pending)
        {
            _logger.LogWarning("The checkout '{SessionId}' of a payment closed as not taken could not be closed, because it is busy or has another payment. It ends when it expires.", sessionId);
        }
    }
}
