using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Services;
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

        return (await GetDefaultAsync(services, paymentMethods, transaction, cancellationToken))?.PaymentMethod?.Describe();
    }

    /// <summary>
    /// Gets whether the payment method may be named to a person: not to the buyer who ordered for an account, whose
    /// payment method pays.
    /// </summary>
    /// <param name="services">The services of the current scope.</param>
    /// <param name="transaction">The transaction.</param>
    /// <param name="person">The person told about the charge.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public static async Task<bool> MayBeNamedToAsync(IServiceProvider services, Transaction transaction, CustomerOwner person, CancellationToken cancellationToken = default)
    {
        CustomerPaymentMethod method = null;

        if (transaction.AutoCharge is { } charge && services.GetService<ISavedPaymentMethodStore>() is { } paymentMethods)
        {
            method = charge.ChargesDefaultPaymentMethod
                ? await GetDefaultAsync(services, paymentMethods, transaction, cancellationToken)
                : string.IsNullOrEmpty(charge.SavedPaymentMethodId) ? null : await paymentMethods.FindByIdAsync(charge.SavedPaymentMethodId, cancellationToken);
        }

        return await TransactionPaymentMethodOwners.MayBeNamedToAsync(
            transaction,
            method,
            person,
            services.GetService<IPartyMembershipService>(),
            services.GetService<IPaymentMethodOwnerResolver>(),
            IsKeptAtCheckout(transaction),
            cancellationToken);
    }

    /// <summary>
    /// Gets whether the transaction is charged, or was, to the payment method the buyer's own checkout kept.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    public static bool IsKeptAtCheckout(Transaction transaction)
        => transaction.AutoCharge is { } charge
            ? string.IsNullOrEmpty(charge.SavedPaymentMethodId) && !string.IsNullOrEmpty(charge.SourceSessionId)
            : transaction.AutoCollection is { KeptAtCheckout: true };

    private static async Task<CustomerPaymentMethod> GetDefaultAsync(IServiceProvider services, ISavedPaymentMethodStore paymentMethods, Transaction transaction, CancellationToken cancellationToken)
    {
        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, services.GetService<IPaymentMethodOwnerResolver>(), cancellationToken);

        return await TransactionPaymentMethodOwners.GetDefaultAsync(paymentMethods, owners, cancellationToken);
    }
}
