using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Whether a completed checkout was paid with a test provider on a store that takes real money. Whatever turns a sale into
/// money (a vendor's payout, a gift card, reward points) gives nothing for it.
/// </summary>
public static class CheckoutTestPayments
{
    /// <summary>
    /// Returns whether any payment that settled the checkout came from a test provider beside the live ones
    /// (<see cref="PaymentProviderCapabilities.RequiresTestPaymentAccess"/>). A site whose only mode is testing has none.
    /// </summary>
    /// <param name="session">The completed checkout.</param>
    /// <param name="providerResolver">The payment provider resolver.</param>
    public static bool IsTestPayment(ICheckoutFlowSession session, ICheckoutPaymentProviderResolver providerResolver)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(providerResolver);

        return session.TryGet<PaymentsMetadata>(out var metadata) &&
            metadata.Payments?.Values.Any(payment =>
                !string.IsNullOrEmpty(payment?.GatewayId) &&
                providerResolver.GetProvider(payment.GatewayId)?.Capabilities?.RequiresTestPaymentAccess == true) == true;
    }
}
