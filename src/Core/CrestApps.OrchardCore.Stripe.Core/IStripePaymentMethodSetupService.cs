using CrestApps.OrchardCore.Stripe.Core.Models;

namespace CrestApps.OrchardCore.Stripe.Core;

/// <summary>
/// Keeps a card on a Stripe customer without taking a payment, on Stripe's own page: a Checkout Session in setup mode. The
/// card is typed at Stripe and never reaches this site.
/// </summary>
public interface IStripePaymentMethodSetupService
{
    /// <summary>
    /// Creates a setup and returns the address of Stripe's page where the card is typed.
    /// </summary>
    /// <param name="model">What the card is kept for and where Stripe sends the person afterwards.</param>
    /// <returns>The setup.</returns>
    Task<CreatePaymentMethodSetupResponse> CreateAsync(CreatePaymentMethodSetupRequest model);

    /// <summary>
    /// Retrieves the authoritative state of a setup.
    /// </summary>
    /// <param name="setupId">The identifier of the setup, a Stripe Checkout Session.</param>
    /// <returns>The setup, or <see langword="null"/> when Stripe has none with that identifier.</returns>
    Task<PaymentMethodSetupDetails> RetrieveAsync(string setupId);
}
