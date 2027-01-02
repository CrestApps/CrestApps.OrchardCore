using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Stripe.ViewModels;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Stripe.Drivers;

/// <summary>
/// Renders the Stripe panel on the generic checkout payment step: the embedded Payment Element the customer
/// enters their card into, and the client handler that confirms it.
/// </summary>
/// <remarks>
/// Card details are entered directly into Stripe's own iframe and confirmed from the browser, so they never
/// reach this application. That is what keeps the site out of PCI scope, and it is why the payment step needs
/// a client-side confirmation round trip rather than a plain form post.
/// </remarks>
public sealed class StripeCheckoutPaymentMethodDisplayDriver : DisplayDriver<CheckoutFlowPaymentMethod>
{
    private readonly IOptionsMonitor<StripeOptions> _stripeOptions;
    private readonly IStripeWalletService _walletService;

    /// <summary>
    /// Initializes a new instance of the <see cref="StripeCheckoutPaymentMethodDisplayDriver"/> class.
    /// </summary>
    /// <param name="stripeOptions">The Stripe options for the tenant, read when the editor is built.</param>
    /// <param name="walletService">The signed-in buyer's saved cards.</param>
    public StripeCheckoutPaymentMethodDisplayDriver(
        IOptionsMonitor<StripeOptions> stripeOptions,
        IStripeWalletService walletService)
    {
        _stripeOptions = stripeOptions;
        _walletService = walletService;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(CheckoutFlowPaymentMethod method, BuildEditorContext context)
        => Initialize<StripeCheckoutPaymentMethodViewModel>(
            "StripeCheckoutPaymentMethod",
            model => StripeCheckoutPaymentPanel.FillAsync(model, method, StripeConstants.ProcessorKey, _stripeOptions.CurrentValue, _walletService))
        .Location("Content")
        .OnGroup(StripeConstants.ProcessorKey);
}
