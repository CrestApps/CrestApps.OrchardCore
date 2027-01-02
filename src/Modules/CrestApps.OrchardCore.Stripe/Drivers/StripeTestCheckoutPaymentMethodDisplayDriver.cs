using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Stripe.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Stripe.Drivers;

/// <summary>
/// Renders the card panel of <see cref="StripeTestCheckoutPaymentProvider"/> on the payment step, with the test keys.
/// </summary>
public sealed class StripeTestCheckoutPaymentMethodDisplayDriver : DisplayDriver<CheckoutFlowPaymentMethod>
{
    private readonly StripeTestGateway _gateway;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeTestCheckoutPaymentMethodDisplayDriver"/> class.
    /// </summary>
    /// <param name="gateway">The Stripe services that use the test keys.</param>
    public StripeTestCheckoutPaymentMethodDisplayDriver(StripeTestGateway gateway)
    {
        _gateway = gateway;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(CheckoutFlowPaymentMethod method, BuildEditorContext context)
        => Initialize<StripeCheckoutPaymentMethodViewModel>(
            "StripeCheckoutPaymentMethod",
            // A kept test card would be missing from the account page that lists, and removes, the kept cards.
            model => StripeCheckoutPaymentPanel.FillAsync(model, method, StripeConstants.TestProcessorKey, _gateway.Options, walletService: null))
        .Location("Content")
        .OnGroup(StripeConstants.TestProcessorKey);
}
