using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.ViewModels;

/// <summary>
/// The saved payment methods of a party the signed-in person pays for, such as their account.
/// </summary>
public class PartyPaymentMethodsViewModel
{
    /// <summary>
    /// Gets or sets the party the payment methods belong to.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the party's name.
    /// </summary>
    public string PartyName { get; set; }

    /// <summary>
    /// Gets or sets the party's saved payment methods, the default first.
    /// </summary>
    public IReadOnlyList<CustomerPaymentMethod> PaymentMethods { get; set; } = [];

    /// <summary>
    /// Gets or sets the providers a payment method can be added with, by key, with their names.
    /// </summary>
    public IReadOnlyList<PaymentMethodSetupOption> SetupProviders { get; set; } = [];
}

/// <summary>
/// A provider a payment method can be added with.
/// </summary>
/// <param name="Key">The provider's key.</param>
/// <param name="DisplayName">The provider's name.</param>
public sealed record PaymentMethodSetupOption(string Key, string DisplayName);
