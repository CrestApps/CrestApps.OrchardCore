using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Finds the payment method an installment plan would be charged to now, for the pages and the AI tools staff charge from.
/// </summary>
internal static class InstallmentPlanPaymentMethod
{
    /// <summary>
    /// Gets the payment method the plan keeps, or, for a plan nobody chose one for that still has a payment to collect,
    /// the payer's default as it is now, not as it was last read.
    /// </summary>
    /// <param name="services">The services of the current scope.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The payment method, or <see langword="null"/> when there is none to charge.</returns>
    public static async Task<SavedPaymentMethod> FindAsync(IServiceProvider services, InstallmentPlan plan, CancellationToken cancellationToken = default)
    {
        var next = plan.Payments?
            .Where(payment => payment.Number > 0 && payment.Status is not (InstallmentPaymentStatus.Paid or InstallmentPaymentStatus.Canceled) && !string.IsNullOrEmpty(payment.TransactionId))
            .MinBy(payment => payment.Number);

        if (!plan.ChargesDefaultPaymentMethod ||
            next is null ||
            services.GetService<ISavedPaymentMethodStore>() is not { } paymentMethods ||
            services.GetService<ITransactionManager>() is not { } transactions ||
            await transactions.FindByIdAsync(next.TransactionId, cancellationToken) is not { } transaction)
        {
            return plan.PaymentMethod;
        }

        var owners = await TransactionPaymentMethodOwners.GetAsync(transaction, services.GetService<IPaymentMethodOwnerResolver>(), cancellationToken);

        return (await TransactionPaymentMethodOwners.GetDefaultAsync(paymentMethods, owners, cancellationToken))?.PaymentMethod;
    }
}
