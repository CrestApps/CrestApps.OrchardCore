using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Names the payment method a scheduled charge would be made to now, for the notices, the pages and the AI tools that tell
/// people about it.
/// </summary>
internal static class ScheduledChargePaymentMethod
{
    /// <summary>
    /// Describes the payment method, such as <c>Visa •••• 4242</c>: the one the charge names, or the payer's default as it is
    /// now, not as it was when the charge was scheduled. A charge that is being processed keeps the one it was made to.
    /// </summary>
    /// <param name="services">The services of the current scope.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The description, or <see langword="null"/> when there is no payment method to charge.</returns>
    public static async Task<string> DescribeAsync(IServiceProvider services, Transaction transaction, CancellationToken cancellationToken = default)
    {
        if (transaction.AutoCharge is not { ChargesDefaultPaymentMethod: true } charge ||
            !string.IsNullOrEmpty(charge.ProcessingAttemptId) ||
            services.GetService<ISavedPaymentMethodStore>() is not { } paymentMethods)
        {
            return transaction.AutoCollection?.PaymentMethodDescription;
        }

        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, services.GetService<IPaymentMethodOwnerResolver>(), cancellationToken);
        var current = await TransactionPaymentMethodOwners.GetDefaultAsync(paymentMethods, owners, cancellationToken);

        return current?.PaymentMethod?.Describe();
    }
}
