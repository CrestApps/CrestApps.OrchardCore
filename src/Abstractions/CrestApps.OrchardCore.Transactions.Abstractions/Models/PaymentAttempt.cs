using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Transactions.Models;

/// <summary>
/// A durable, per-obligation record of a single interaction with a payment provider. It is persisted in
/// the tenant database (never only in a distributed cache) and is the source of truth used to reconcile
/// what actually happened at the provider against what the checkout believes. Persisting it before the
/// provider call, and updating it with the provider's returned reference immediately after, is what
/// guarantees no orphaned charges when a multi-obligation checkout partially fails or a node crashes.
/// </summary>
public sealed class PaymentAttempt : CatalogItem, ITimestampedModel
{
    /// <summary>
    /// The YesSql document identifier.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the version of the stored document this copy was read from. Saving a copy another process has changed
    /// since fails with a concurrency conflict instead of putting back what it said before.
    /// </summary>
    public long Version { get; set; }

    /// <summary>
    /// The checkout session this attempt belongs to.
    /// </summary>
    public string SessionId { get; set; }

    /// <summary>
    /// The reference type of the checkout this attempt belongs to, copied from the session when the attempt
    /// is created.
    /// </summary>
    /// <remarks>
    /// It is denormalized onto the attempt deliberately. The ledger is what reporting and reconciliation
    /// read, and a session can be pruned long before the money it took stops mattering, so an attempt that
    /// could only name its purchase by joining to a session would eventually be unable to name it at all.
    /// </remarks>
    public string ReferenceType { get; set; }

    /// <summary>
    /// The reference id of the checkout this attempt belongs to.
    /// </summary>
    public string ReferenceId { get; set; }

    /// <summary>
    /// The key of the payment provider handling the attempt (for example the Stripe processor key).
    /// </summary>
    public string ProviderKey { get; set; }

    /// <summary>
    /// The obligation this attempt settles. For a multi-interval checkout each recurring group and the
    /// one-time amount get their own obligation id, so a partial failure is always attributable.
    /// </summary>
    public string ObligationId { get; set; }

    /// <summary>
    /// The idempotency key sent to the provider so a retried attempt never double-charges.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// The amount the attempt is expected to charge, before tax, in the invoice currency.
    /// </summary>
    public decimal ExpectedAmount { get; set; }

    /// <summary>
    /// The tax expected to be charged with this attempt, in the invoice currency.
    /// </summary>
    public decimal ExpectedTaxAmount { get; set; }

    /// <summary>
    /// The ISO-4217 currency code of the attempt.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// The current lifecycle state of the attempt.
    /// </summary>
    public PaymentAttemptState State { get; set; }

    /// <summary>
    /// The provider's authoritative reference for this attempt (for example a PaymentIntent or remote
    /// subscription id). Stored as soon as the provider returns it so the resource is never lost even if a
    /// later step in the same checkout fails.
    /// </summary>
    public string ProviderReference { get; set; }

    /// <summary>
    /// The checkout transaction id recorded in the session's payment metadata once the attempt succeeds.
    /// </summary>
    public string TransactionId { get; set; }

    /// <summary>
    /// The provider mode the attempt ran in (for example test or live).
    /// </summary>
    public GatewayMode GatewayMode { get; set; }

    /// <summary>
    /// The amount the provider confirmed it actually charged, before tax, in the invoice currency. Set
    /// only when the provider's authoritative verification succeeds, so the confirmed payment can always
    /// be rebuilt from the durable ledger without trusting session metadata.
    /// </summary>
    public decimal ConfirmedAmount { get; set; }

    /// <summary>
    /// The tax the provider confirmed it actually collected with this attempt, in the invoice currency.
    /// </summary>
    public decimal ConfirmedTaxAmount { get; set; }

    /// <summary>
    /// The immutable tax determination captured when the attempt was confirmed, persisted so historical
    /// tax is never recalculated with current rules.
    /// </summary>
    public TaxSnapshot TaxSnapshot { get; set; }

    /// <summary>
    /// The reason the attempt failed, when <see cref="State"/> is <see cref="PaymentAttemptState.Failed"/>.
    /// </summary>
    public string FailureReason { get; set; }

    /// <summary>
    /// Gets or sets what can be done about the failure, one of <see cref="PaymentFailureKinds"/> or a provider's own kind,
    /// when the provider said. <see langword="null"/> is handled like <see cref="PaymentFailureKinds.Retryable"/>.
    /// </summary>
    public string FailureKind { get; set; }

    /// <summary>
    /// Gets or sets whether the server made the charge with a payment method kept earlier, without the payer present.
    /// Nobody can finish or repeat it in a browser, so while it is open it stands for the debt it pays. Its declines are
    /// never counted by the card-testing protection, whichever path reports them.
    /// </summary>
    public bool IsOffSession { get; set; }

    /// <summary>
    /// Gets or sets whether the provider was asked for a charge that needs nothing more from the payer and has not
    /// answered: the money may have been taken. It is set and saved before the provider is asked, so a process that stops
    /// in between leaves it set, and it is cleared by the provider's answer. Until then the charge is only ever repeated
    /// with the same <see cref="IdempotencyKey"/>.
    /// </summary>
    public bool IsUnanswered { get; set; }

    /// <summary>
    /// Gets or sets when the provider was last asked to begin or make this payment, in UTC. It is when the payer last
    /// opened a payment they make in their browser, and when a charge without an answer was last repeated.
    /// </summary>
    public DateTime? AskedUtc { get; set; }

    /// <summary>
    /// Gets or sets since when the provider has been settling the payment, in UTC, for a payment that clears days after it
    /// is accepted, such as a bank debit. <see langword="null"/> when the payment isn't settling.
    /// </summary>
    public DateTime? SettlingUtc { get; set; }

    /// <summary>
    /// Gets or sets the provider's reference of the customer an off-session charge was made to, so the same charge can be
    /// repeated exactly while its outcome is unknown.
    /// </summary>
    public string CustomerReference { get; set; }

    /// <summary>
    /// Gets or sets the provider's reference of the payment method an off-session charge was made to.
    /// </summary>
    public string PaymentMethodReference { get; set; }

    /// <summary>
    /// Gets or sets when the payer's bank returned the payment after it had cleared, in UTC, when
    /// <see cref="State"/> is <see cref="PaymentAttemptState.Returned"/>.
    /// </summary>
    public DateTime? ReturnedUtc { get; set; }

    /// <summary>
    /// Gets or sets the code of the return, such as <c>R01</c>. The words are in <see cref="FailureReason"/>.
    /// </summary>
    public string ReturnCode { get; set; }

    /// <summary>
    /// Gets or sets when the return was posted on what the payment paid, in UTC. A returned attempt without it is posted
    /// again by the reconciliation sweep.
    /// </summary>
    public DateTime? ReturnPostedUtc { get; set; }

    /// <summary>
    /// Gets or sets the kinds of payment issue recorded for the attempt itself, such as an outcome that stayed unknown or
    /// a return, so each is recorded once.
    /// </summary>
    public IList<string> ReportedIssues { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the attempt was set aside, never charged, because the checkout's total changed before it
    /// was paid. A superseded attempt doesn't count toward the checkout's payments at all.
    /// </summary>
    public bool IsSuperseded { get; set; }

    /// <summary>
    /// Gets or sets how risky the gateway's fraud checks rated the payment: <c>normal</c>, <c>elevated</c> or
    /// <c>highest</c>, or <see langword="null"/> when it doesn't rate payments.
    /// </summary>
    public string RiskLevel { get; set; }

    /// <summary>
    /// Gets or sets the gateway's fraud score of the payment, from 0 to 99, when it gives one.
    /// </summary>
    public int? RiskScore { get; set; }

    /// <summary>
    /// The UTC time the attempt was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// The UTC time the attempt was last updated.
    /// </summary>
    public DateTime UpdatedUtc { get; set; }
}
