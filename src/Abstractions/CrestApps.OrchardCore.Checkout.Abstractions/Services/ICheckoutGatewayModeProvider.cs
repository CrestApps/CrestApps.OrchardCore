using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Payments;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Says which of its two environments, live or testing, a payment provider charges in now, for a provider that has both.
/// A payment method kept in one can never be charged in the other, so the saved payment methods of the other one are left
/// out. It only reads settings: it is asked while saved payment methods are read, also on a site whose provider is not set
/// up. A provider without a mode registers none, and all its payment methods can be charged.
/// </summary>
public interface ICheckoutGatewayModeProvider
{
    /// <summary>
    /// Gets the key of the payment provider. It matches <see cref="ICheckoutPaymentProvider.Key"/>.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Gets the environment the provider charges in now.
    /// </summary>
    GatewayMode Mode { get; }
}

/// <summary>
/// Tells the saved payment methods of a provider's current mode from those kept in its other one.
/// </summary>
public static class SavedPaymentMethodModes
{
    /// <summary>
    /// Gets whether a payment method was kept in the mode its provider charges in now. One with no recorded mode, kept
    /// before modes were recorded or by a provider that has none, counts as one of the current mode.
    /// </summary>
    /// <param name="paymentMethod">The payment method.</param>
    /// <param name="providers">The providers that have modes.</param>
    /// <returns><see langword="false"/> when it was kept in the provider's other mode.</returns>
    public static bool IsOfCurrentMode(this SavedPaymentMethod paymentMethod, IEnumerable<ICheckoutGatewayModeProvider> providers)
    {
        if (paymentMethod?.GatewayMode is not { } mode)
        {
            return true;
        }

        var provider = providers?.FirstOrDefault(candidate => string.Equals(candidate.Key, paymentMethod.ProviderKey, StringComparison.OrdinalIgnoreCase));

        return provider is null || provider.Mode == mode;
    }

    /// <summary>
    /// Gets the default of an owner's payment methods as a list shows it: the one marked default for the provider's current
    /// mode, expired or not, or <see langword="null"/> when none is.
    /// </summary>
    /// <param name="methods">The owner's payment methods, as <see cref="ISavedPaymentMethodStore.ListAsync(Parties.Models.PartyRef, CancellationToken)"/> orders them.</param>
    /// <param name="providers">The providers that have modes.</param>
    /// <returns>The default payment method, or <see langword="null"/>.</returns>
    public static CustomerPaymentMethod FindDefault(this IEnumerable<CustomerPaymentMethod> methods, IEnumerable<ICheckoutGatewayModeProvider> providers)
        => methods?.FirstOrDefault(method => method.IsDefault && method.PaymentMethod.IsOfCurrentMode(providers));
}
