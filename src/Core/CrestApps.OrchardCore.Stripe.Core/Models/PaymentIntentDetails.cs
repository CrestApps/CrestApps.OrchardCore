namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// The authoritative details of a Stripe PaymentIntent as reported by the Stripe API. Amounts are the
/// integer minor units Stripe settles in; callers convert them to major units with <see cref="StripeCurrency"/>.
/// </summary>
public sealed class PaymentIntentDetails
{
    /// <summary>
    /// Gets or sets the Stripe PaymentIntent identifier.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the Stripe status of the PaymentIntent (for example <c>succeeded</c> or <c>canceled</c>).
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the amount intended to be collected, in the currency's minor units.
    /// </summary>
    public long Amount { get; set; }

    /// <summary>
    /// Gets or sets the amount actually collected, in the currency's minor units.
    /// </summary>
    public long AmountReceived { get; set; }

    /// <summary>
    /// Gets or sets the ISO-4217 currency code of the PaymentIntent.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the PaymentIntent ran against Stripe live mode.
    /// </summary>
    public bool LiveMode { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the latest charge produced by the PaymentIntent, when available.
    /// </summary>
    public string LatestChargeId { get; set; }

    /// <summary>
    /// Gets or sets how risky Stripe Radar rated the latest charge: <c>normal</c>, <c>elevated</c> or <c>highest</c>.
    /// </summary>
    public string RiskLevel { get; set; }

    /// <summary>
    /// Gets or sets Stripe Radar's score of the latest charge, from 0 to 99, when the account has one.
    /// </summary>
    public int? RiskScore { get; set; }

    /// <summary>
    /// Gets or sets the Stripe customer the PaymentIntent was created for, when any.
    /// </summary>
    public string CustomerId { get; set; }

    /// <summary>
    /// Gets or sets the payment method the PaymentIntent was confirmed with, when any.
    /// </summary>
    public string PaymentMethodId { get; set; }

    /// <summary>
    /// Gets or sets the PaymentIntent's <c>setup_future_usage</c>, which is <c>off_session</c> when the payment
    /// method was kept for later charges without the customer present.
    /// </summary>
    public string SetupFutureUsage { get; set; }

    /// <summary>
    /// Gets or sets whether the site made the charge without the customer present, as the PaymentIntent's own metadata says.
    /// Nobody can finish such a payment in a browser.
    /// </summary>
    public bool IsOffSessionCharge { get; set; }

    /// <summary>
    /// Gets or sets the explanation of the most recent failed confirmation, when any.
    /// </summary>
    public string LastPaymentErrorMessage { get; set; }
}
