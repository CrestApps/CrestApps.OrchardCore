using CrestApps.OrchardCore.Payments;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The test payment provider never takes real money.
/// </summary>
internal sealed class TestGatewayModeProvider : ICheckoutGatewayModeProvider
{
    /// <inheritdoc/>
    public string Key
        => TestCheckoutPaymentProvider.ProviderKey;

    /// <inheritdoc/>
    public GatewayMode Mode
        => GatewayMode.Testing;
}
