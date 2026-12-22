using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Describes a card kept on a Stripe customer as the checkout keeps it: Stripe's references to charge it by, and what
/// tells a person which card it is.
/// </summary>
internal static class StripeSavedPaymentMethods
{
    /// <summary>
    /// Builds the saved payment method of a card kept on a customer. When Stripe can't describe the card it is still kept,
    /// because the references are enough to charge it.
    /// </summary>
    /// <param name="paymentMethodService">The service the card's details are read with.</param>
    /// <param name="customerId">The Stripe customer the card is kept on.</param>
    /// <param name="paymentMethodId">The Stripe payment method.</param>
    /// <param name="isLive">Whether Stripe says the card is kept in live mode.</param>
    /// <returns>The saved payment method.</returns>
    public static async Task<SavedPaymentMethod> DescribeAsync(IStripePaymentMethodService paymentMethodService, string customerId, string paymentMethodId, bool isLive)
    {
        var savedPaymentMethod = new SavedPaymentMethod
        {
            ProviderKey = StripeConstants.ProcessorKey,
            CustomerReference = customerId,
            PaymentMethodReference = paymentMethodId,
            GatewayMode = isLive ? GatewayMode.Live : GatewayMode.Testing,
        };

        var information = await paymentMethodService.GetInformationAsync(paymentMethodId);

        if (information?.Card is { } card)
        {
            savedPaymentMethod.Brand = card.Brand;
            savedPaymentMethod.Last4 = card.LastFour;
            savedPaymentMethod.ExpirationMonth = card.ExpirationMonth > 0 ? (int)card.ExpirationMonth : null;
            savedPaymentMethod.ExpirationYear = card.ExpirationYear > 0 ? (int)card.ExpirationYear : null;
        }

        return savedPaymentMethod;
    }
}
