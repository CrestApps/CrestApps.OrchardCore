using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Says whether Stripe charges in live or test mode now, so cards kept in the other mode are left out.
/// </summary>
internal sealed class StripeGatewayModeProvider : ICheckoutGatewayModeProvider
{
    private readonly IOptionsMonitor<StripeOptions> _options;

    public StripeGatewayModeProvider(IOptionsMonitor<StripeOptions> options)
    {
        _options = options;
    }

    /// <inheritdoc/>
    public string Key => StripeConstants.ProcessorKey;

    /// <inheritdoc/>
    public GatewayMode Mode => _options.CurrentValue.IsLive ? GatewayMode.Live : GatewayMode.Testing;
}
