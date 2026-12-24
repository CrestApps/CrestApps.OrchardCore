namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The result of <see cref="ICheckoutPaymentProvider.BeginAsync"/>. It tells the checkout how to hand the
/// customer off to the provider and, critically, returns the provider's authoritative reference so it can
/// be persisted on the attempt immediately.
/// </summary>
public sealed class PaymentBeginResult
{
    /// <summary>
    /// Whether the provider accepted the request to begin payment.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// The provider's authoritative reference for the interaction (for example a PaymentIntent id). Always
    /// set when <see cref="Succeeded"/> is <c>true</c> so it can be recorded on the attempt right away.
    /// </summary>
    public string ProviderReference { get; set; }

    /// <summary>
    /// For hosted-checkout providers, the absolute URL the customer must be redirected to.
    /// </summary>
    public string RedirectUrl { get; set; }

    /// <summary>
    /// For embedded-element providers, the client secret or token the front end needs to confirm payment.
    /// </summary>
    public string ClientSecret { get; set; }

    /// <summary>
    /// Whether the customer must complete an additional action (for example 3-D Secure) before the payment
    /// can be confirmed.
    /// </summary>
    public bool RequiresAction { get; set; }

    /// <summary>
    /// The error message when <see cref="Succeeded"/> is <c>false</c>.
    /// </summary>
    public string ErrorMessage { get; set; }

    /// <summary>
    /// Whether the provider reached the gateway and the payment was refused (for example a declined card on a
    /// charge confirmed server-side), as opposed to the payment never having been started. A declined attempt
    /// is final: the engine records it as failed instead of leaving it for a retry to resume.
    /// </summary>
    public bool Declined { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="Declined"/> is about the request rather than the money, such as a
    /// parameter the provider doesn't accept: the provider answered without looking at an earlier request with the same
    /// idempotency key. It ends a charge asked for the first time, but not one that was asked before and never answered.
    /// </summary>
    public bool RefusedBeforeCharging { get; set; }

    /// <summary>
    /// Whether the gateway refused a charge made without the payer present because the card's bank asked the
    /// cardholder to approve it (for example a 3-D Secure challenge). Such a payment can only be taken with the payer
    /// present, so the caller asks them to pay it themselves instead of trying the card again. It is always also
    /// <see cref="Declined"/>.
    /// </summary>
    public bool RequiresAuthentication { get; set; }

    /// <summary>
    /// Gets or sets the brand of the card being charged, such as <c>visa</c>, <c>mastercard</c> or <c>amex</c>, when
    /// the provider knows it. A caller that authenticates the payer outside the provider uses it to pick the card
    /// network's 3-D Secure directory server.
    /// </summary>
    public string CardBrand { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the provider was asked for a charge that needs nothing more from the payer
    /// and it isn't known whether it was taken: the connection was lost, or the provider answered with an error that
    /// decides nothing. The checkout keeps the payment open, repeats it only with the same idempotency key, and charges
    /// nothing else for the same debt until the provider answers.
    /// </summary>
    public bool OutcomeUnknown { get; set; }

    /// <summary>
    /// Gets or sets what can be done about a refused payment, one of
    /// <see cref="CrestApps.OrchardCore.Payments.PaymentFailureKinds"/> or the provider's own kind, when
    /// <see cref="Declined"/> is <see langword="true"/>. <see langword="null"/> is handled like
    /// <see cref="CrestApps.OrchardCore.Payments.PaymentFailureKinds.Retryable"/>.
    /// </summary>
    public string FailureKind { get; set; }

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    /// <param name="providerReference">The provider's authoritative reference.</param>
    public static PaymentBeginResult Success(string providerReference)
        => new() { Succeeded = true, ProviderReference = providerReference };

    /// <summary>
    /// Creates a failed result: the payment was not started and nothing was charged. A provider that can't tell uses
    /// <see cref="Unresolved"/> instead.
    /// </summary>
    /// <param name="errorMessage">The error message.</param>
    public static PaymentBeginResult Failure(string errorMessage)
        => new() { Succeeded = false, ErrorMessage = errorMessage };

    /// <summary>
    /// Creates a result for a payment the gateway refused.
    /// </summary>
    /// <param name="errorMessage">The gateway's explanation, suitable to show the payer.</param>
    /// <param name="providerReference">The reference of the refused payment, when the gateway created one.</param>
    public static PaymentBeginResult Decline(string errorMessage, string providerReference = null)
        => new() { Succeeded = false, Declined = true, ErrorMessage = errorMessage, ProviderReference = providerReference };

    /// <summary>
    /// Creates a result for a charge made without the payer present that the card's bank wants the cardholder to
    /// approve (<see cref="RequiresAuthentication"/>).
    /// </summary>
    /// <param name="errorMessage">The explanation, suitable to show the payer.</param>
    /// <param name="providerReference">The reference of the refused payment, when the gateway created one.</param>
    public static PaymentBeginResult AuthenticationRequired(string errorMessage, string providerReference = null)
        => new() { Succeeded = false, Declined = true, RequiresAuthentication = true, ErrorMessage = errorMessage, ProviderReference = providerReference };

    /// <summary>
    /// Creates a result for a charge that may or may not have been taken (<see cref="OutcomeUnknown"/>).
    /// </summary>
    /// <param name="errorMessage">What went wrong, for an operator.</param>
    /// <param name="providerReference">The reference of the payment, when the provider gave one.</param>
    public static PaymentBeginResult Unresolved(string errorMessage, string providerReference = null)
        => new() { Succeeded = false, OutcomeUnknown = true, ErrorMessage = errorMessage, ProviderReference = providerReference };
}
