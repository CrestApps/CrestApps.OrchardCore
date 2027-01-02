using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Stripe.ViewModels;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Stripe.Drivers;

/// <summary>
/// Fills the card panel of the payment step, for the payment method that uses the site's keys and the one that uses the test
/// keys beside them.
/// </summary>
internal static class StripeCheckoutPaymentPanel
{
    /// <summary>
    /// Fills the panel's model.
    /// </summary>
    /// <param name="model">The model to fill.</param>
    /// <param name="method">The payment method being shown.</param>
    /// <param name="providerKey">The key of the payment provider the panel pays with.</param>
    /// <param name="stripeOptions">The keys the panel pays with.</param>
    /// <param name="walletService">The signed-in buyer's saved cards, in the mode of the keys, or <see langword="null"/> to offer none.</param>
    public static async ValueTask FillAsync(
        StripeCheckoutPaymentMethodViewModel model,
        CheckoutFlowPaymentMethod method,
        string providerKey,
        StripeOptions stripeOptions,
        IStripeWalletService walletService)
    {
        model.ProviderKey = providerKey;
        model.SessionId = method.Flow.Session.SessionId;
        model.PublishableKey = stripeOptions.PublishableKey;
        model.IsLive = stripeOptions.IsLive;
        model.SavePaymentMethod = method.SavePaymentMethod;

        if (method.Flow?.Session is not null && method.Flow.Session.TryGet<CheckoutInvoice>(out var invoice))
        {
            model.HasRecurringItems = invoice.GetRecurringGroups().Count > 0;

            var currency = string.IsNullOrEmpty(invoice.Currency) ? method.Flow.Session.Currency : invoice.Currency;

            // A wallet sheet must show what is being paid, so the buttons are offered only when there is a
            // positive amount due now to show.
            if (invoice.AmountDue > 0m && !string.IsNullOrEmpty(currency))
            {
                model.WalletAmount = StripeCurrency.ToMinorUnits(invoice.AmountDue, currency);
                model.WalletCurrency = currency.ToLowerInvariant();
            }
        }

        // A signed-in buyer paying for a one-time purchase can keep the card, or pay with one they kept. A
        // subscription or installments keep their card for later charges on their own terms.
        var ownerId = method.Flow?.Session?.OwnerId;

        model.CanUseSavedCards = walletService is not null && !string.IsNullOrEmpty(ownerId) && !model.HasRecurringItems && !model.SavePaymentMethod;

        if (model.CanUseSavedCards && !string.IsNullOrEmpty(stripeOptions.PublishableKey))
        {
            model.SavedCards = await walletService.ListCardsAsync(ownerId);
        }
    }
}
