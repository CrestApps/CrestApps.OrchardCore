using CrestApps.OrchardCore.Checkout.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Closing a payment that a person found was never taken.
/// </summary>
public sealed partial class DefaultTransactionCommandService
{
    // Ends the checkout of a payment that was closed as not taken, which is stored by now. It has a scope of its own, since a
    // checkout that can't be ended leaves its scope saving nothing any more, and who closed the payment is still to be noted.
    // One that can't be ended now expires.
    private async Task EndCheckoutAsync(string sessionId, CancellationToken cancellationToken)
    {
        try
        {
            if (ShellScope.Current is null)
            {
                await EndCheckoutAsync(_serviceProvider, sessionId, cancellationToken);

                return;
            }

            await ShellScope.UsingChildScopeAsync(scope => EndCheckoutAsync(scope.ServiceProvider, sessionId, cancellationToken));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The checkout '{SessionId}' of a payment closed as not taken could not be closed. It ends when it expires.", sessionId);
        }
    }

    // After a payment the payer made failed, the engine leaves the checkout open for another one, and it leaves a checkout that
    // is busy for later. This payment was closed for good, so its checkout is too, and its old page can't start another payment
    // of the same debt. One the buyer is paying another way just now is left to that payment.
    private async Task EndCheckoutAsync(IServiceProvider services, string sessionId, CancellationToken cancellationToken)
    {
        var checkoutEngine = services.GetRequiredService<ICheckoutEngine>();
        var status = (await checkoutEngine.TryCompleteAsync(sessionId, cancellationToken))?.Status;

        if (status is not (CheckoutCompletionStatus.Blocked or CheckoutCompletionStatus.Pending) ||
            (status == CheckoutCompletionStatus.Pending && await HasOpenAttemptAsync(services, sessionId, cancellationToken)))
        {
            return;
        }

        var closed = await checkoutEngine.CloseUnpaidAsync(sessionId, "Closed as not taken.", cancellationToken);

        if (closed?.Status == CheckoutCompletionStatus.Pending)
        {
            _logger.LogWarning("The checkout '{SessionId}' of a payment closed as not taken could not be closed, because it is busy or has another payment. It ends when it expires.", sessionId);
        }
    }
}
