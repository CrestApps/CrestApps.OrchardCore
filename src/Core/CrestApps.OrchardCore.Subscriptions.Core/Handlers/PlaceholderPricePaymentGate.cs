using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Refuses a payment for real money for a plan whose price is still the example a recipe gave it. Test payments go through,
/// so a store can be tried out before its prices are decided.
/// </summary>
public sealed class PlaceholderPricePaymentGate : ICheckoutPaymentGate
{
    private readonly IContentManager _contentManager;
    private readonly IEnumerable<ICheckoutGatewayModeProvider> _gatewayModes;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaceholderPricePaymentGate"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager the plan is read with.</param>
    /// <param name="gatewayModes">The payment providers that have a live and a testing environment.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public PlaceholderPricePaymentGate(
        IContentManager contentManager,
        IEnumerable<ICheckoutGatewayModeProvider> gatewayModes,
        IStringLocalizer<PlaceholderPricePaymentGate> stringLocalizer)
    {
        _contentManager = contentManager;
        _gatewayModes = gatewayModes;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession session ||
            !SubscriptionCheckout.IsSubscriptionReference(session.ReferenceType) ||
            string.IsNullOrEmpty(session.ReferenceId) ||
            !_gatewayModes.IsLivePayment(context.ProviderKey))
        {
            return;
        }

        // The version the checkout bills: a plan whose price was decided after it began would still charge the example.
        var plan = string.IsNullOrEmpty(session.ReferenceVersionId) ? null : await _contentManager.GetVersionAsync(session.ReferenceVersionId);

        if ((plan ?? await _contentManager.GetAsync(session.ReferenceId)).HasPlaceholderPrice())
        {
            context.Refuse(S["This plan can't be bought yet: the store hasn't decided its price. You weren't charged."]);
        }
    }
}
