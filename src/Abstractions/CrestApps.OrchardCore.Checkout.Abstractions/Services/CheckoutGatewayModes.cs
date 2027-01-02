using CrestApps.OrchardCore.Payments;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Tells the payments of a store that are for real money from those that only try it out.
/// </summary>
public static class CheckoutGatewayModes
{
    /// <summary>
    /// Gets whether a payment provider of the store charges in its live environment now.
    /// </summary>
    /// <param name="providers">The providers that have modes.</param>
    public static bool TakesLivePayments(this IEnumerable<ICheckoutGatewayModeProvider> providers)
        => providers?.Any(provider => provider.Mode == GatewayMode.Live) == true;

    /// <summary>
    /// Gets whether a payment is for real money. A provider without a mode, such as Pay Later, follows the store's other
    /// providers, and is for real money in a store that has none.
    /// </summary>
    /// <param name="providers">The providers that have modes.</param>
    /// <param name="providerKey">The key of the provider the buyer pays with.</param>
    public static bool IsLivePayment(this IEnumerable<ICheckoutGatewayModeProvider> providers, string providerKey)
    {
        var modes = (providers ?? []).ToArray();
        var own = modes.FirstOrDefault(provider => string.Equals(provider.Key, providerKey, StringComparison.OrdinalIgnoreCase));

        return own is null
            ? modes.Length == 0 || modes.TakesLivePayments()
            : own.Mode == GatewayMode.Live;
    }
}
