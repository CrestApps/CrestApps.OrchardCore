using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// What a <see cref="ICheckoutPaymentMethodSetupProvider"/> keeps a payment method for.
/// </summary>
public sealed class PaymentMethodSetupContext
{
    /// <summary>
    /// Gets the party the payment method is kept for, such as an account.
    /// </summary>
    public PartyRef Owner { get; init; }

    /// <summary>
    /// Gets the owner's name, for the provider's customer record, or <see langword="null"/>.
    /// </summary>
    public string OwnerName { get; init; }

    /// <summary>
    /// Gets the owner's billing e-mail address, for the provider's customer record, or <see langword="null"/>.
    /// </summary>
    public string OwnerEmail { get; init; }

    /// <summary>
    /// Gets the identifier of the signed-in user who adds the payment method.
    /// </summary>
    public string UserId { get; init; }

    /// <summary>
    /// Gets the address the provider sends the person back to when they finish at its page. It already has a query, to
    /// which the provider adds its own reference for the setup.
    /// </summary>
    public string ReturnUrl { get; init; }

    /// <summary>
    /// Gets the address the provider sends the person back to when they stop at its page.
    /// </summary>
    public string CancelUrl { get; init; }

    /// <summary>
    /// Gets what the provider's own fields posted when the setup begins, and what the provider added to
    /// <see cref="ReturnUrl"/> when it is finished. It comes from the browser, so nothing in it is trusted.
    /// </summary>
    public IReadOnlyDictionary<string, string> ProviderData { get; init; } = new Dictionary<string, string>();
}
