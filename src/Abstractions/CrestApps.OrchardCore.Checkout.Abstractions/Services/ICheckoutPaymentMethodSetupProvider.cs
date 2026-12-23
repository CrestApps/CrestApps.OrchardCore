namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// An optional capability a <see cref="ICheckoutPaymentProvider"/> implements when it can keep a payment method for a party
/// without taking a payment, so a person can add one from a payment methods page, such as an account admin adding a
/// card for their account's automatic payments. The provider keeps the method its own way: at once, or after the person
/// finishes at the provider's page and is sent back. What it kept is added to <see cref="ISavedPaymentMethodStore"/> by
/// the caller.
/// </summary>
public interface ICheckoutPaymentMethodSetupProvider
{
    /// <summary>
    /// Gets the key of the provider this capability belongs to. It matches <see cref="ICheckoutPaymentProvider.Key"/>.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Starts keeping a payment method for the owner. The result holds the kept method when the provider kept it at
    /// once, or the address of the provider's page where the person finishes; the provider then sends them to
    /// <see cref="PaymentMethodSetupContext.ReturnUrl"/>, to which it adds its own reference for the setup, and the caller
    /// finishes with <see cref="CompleteSetupAsync"/>.
    /// </summary>
    /// <param name="context">What to keep a payment method for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PaymentMethodSetupResult> BeginSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finishes a setup the person completed at the provider's page and reads back the method kept. The provider's
    /// reference comes from the browser, so the provider asks its own gateway which owner and user the setup was begun for,
    /// and keeps nothing when they are not the context's.
    /// </summary>
    /// <param name="context">The owner and the user the setup was begun for, with what the provider added to the return
    /// address in <see cref="PaymentMethodSetupContext.ProviderData"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PaymentMethodSetupResult> CompleteSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default);
}
