using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The result of <see cref="ICheckoutPaymentProvider.VerifyAsync"/>, describing the provider's
/// authoritative view of an attempt.
/// </summary>
public sealed class PaymentVerificationResult
{
    /// <summary>
    /// The authoritative status reported by the provider.
    /// </summary>
    public PaymentStatus Status { get; set; }

    /// <summary>
    /// The provider transaction id for a settled payment.
    /// </summary>
    public string TransactionId { get; set; }

    /// <summary>
    /// Whether <see cref="Amount"/> and <see cref="Currency"/> are the provider's authoritative record of
    /// what was charged. Providers that actually move money (for example Stripe) set this to <c>true</c>,
    /// which makes the checkout validate the charged amount and currency against the attempt before it
    /// settles the obligation. Deferred providers that never touch a processor (for example Pay Later) set
    /// this to <c>false</c>, so the checkout accepts the confirmation without an amount cross-check.
    /// </summary>
    public bool ReportsAuthoritativeAmount { get; set; }

    /// <summary>
    /// The amount the provider actually charged, in the invoice currency.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// The tax the provider actually collected, when it collects tax dynamically.
    /// </summary>
    public decimal TaxAmount { get; set; }

    /// <summary>
    /// The immutable tax determination the provider (or checkout) captured for the charge.
    /// </summary>
    public TaxSnapshot TaxSnapshot { get; set; }

    /// <summary>
    /// The ISO-4217 currency the provider charged in.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// The provider mode the charge ran in (for example test or live).
    /// </summary>
    public GatewayMode GatewayMode { get; set; }

    /// <summary>
    /// Gets or sets how risky the gateway's fraud checks rated the payment: <c>normal</c>, <c>elevated</c> or
    /// <c>highest</c>, or <see langword="null"/> when the gateway doesn't rate payments.
    /// </summary>
    public string RiskLevel { get; set; }

    /// <summary>
    /// Gets or sets the gateway's fraud score of the payment, from 0 (safe) to 99, when it gives one.
    /// </summary>
    public int? RiskScore { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the provider couldn't be asked, or can't know yet, so that
    /// <see cref="PaymentStatus.Unknown"/> doesn't mean it has no payment. A caller that would charge the same debt again
    /// waits.
    /// </summary>
    public bool CouldNotCheck { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a <see cref="PaymentStatus.Unknown"/> payment only waits for the payer, such as
    /// for another card, so nothing is taken until they do something. Leave it unset when the provider can't tell: the
    /// payment may then be on its way, and nobody is asked to pay for something else of the same checkout meanwhile.
    /// </summary>
    public bool AwaitsPayer { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a <see cref="PaymentStatus.Failed"/> payment ended without a card being
    /// declined: it was canceled, it ran out of time, or the provider never answered it and has no payment for it. Nobody
    /// tried a card that was refused, so the card-testing protection doesn't count it.
    /// </summary>
    public bool EndedWithoutDecline { get; set; }

    /// <summary>
    /// Gets or sets why the payment failed, in the provider's words, when <see cref="Status"/> is
    /// <see cref="PaymentStatus.Failed"/>.
    /// </summary>
    public string FailureReason { get; set; }

    /// <summary>
    /// Gets or sets what can be done about the failure, one of <see cref="PaymentFailureKinds"/> or the provider's own
    /// kind. <see langword="null"/> is handled like <see cref="PaymentFailureKinds.Retryable"/>.
    /// </summary>
    public string FailureKind { get; set; }
}
