namespace CrestApps.OrchardCore.Payments;

/// <summary>
/// Extends the payment event contexts.
/// </summary>
public static class PaymentEventContextExtensions
{
    /// <summary>
    /// Returns whether an event may change a stored record: the provider that sent it is the one the record was made
    /// with. The identifiers in an event are only as trustworthy as the secret that signed it, so an event of a test
    /// provider never changes a record of the live one beside it. Two test records match whatever their provider, because
    /// the test payments of a site change provider when the site starts or stops charging for real.
    /// </summary>
    /// <param name="context">The event.</param>
    /// <param name="providerKey">The provider the record was made with.</param>
    /// <param name="gatewayMode">The mode the record was made in.</param>
    public static bool IsAbout(this PaymentEventContextBase context, string providerKey, GatewayMode gatewayMode)
    {
        ArgumentNullException.ThrowIfNull(context);

        return string.IsNullOrEmpty(context.GatewayId) ||
            string.IsNullOrEmpty(providerKey) ||
            string.Equals(context.GatewayId, providerKey, StringComparison.OrdinalIgnoreCase) ||
            (context.GatewayMode == GatewayMode.Testing && gatewayMode == GatewayMode.Testing);
    }
}
