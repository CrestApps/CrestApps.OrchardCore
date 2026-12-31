namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Takes what a payment provider learns about a payment after the checkout asked for it: a payment that was settling
/// cleared or failed days later, or one that had cleared was returned by the payer's bank. A provider module calls it from
/// its webhook or its own sweep; the checkout, the transaction ledger and the invoices follow.
/// </summary>
/// <remarks>
/// <para>
/// Every call may be repeated and may come in any order: a payment is recorded, failed or returned once. A caller lets the
/// provider deliver its notice again when the result is <see cref="PaymentResolutionStatus.TryAgain"/> or
/// <see cref="PaymentResolutionStatus.NotFound"/>, or when the call throws (a <c>ConcurrencyException</c> included).
/// </para>
/// <para>
/// A payment that cleared or failed is confirmed with <see cref="ICheckoutPaymentProvider.VerifyAsync"/>, so the provider
/// module updates its own record first and then reports it here.
/// </para>
/// </remarks>
public interface IPaymentResolutionService
{
    /// <summary>
    /// Reports that a payment that was settling cleared. The checkout is completed, so the payment is recorded and its
    /// receipt is sent.
    /// </summary>
    /// <param name="payment">The payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PaymentResolutionResult> ClearedAsync(PaymentResolutionContext payment, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reports that a payment that was settling failed. What can be done about it comes from
    /// <see cref="PaymentVerificationResult.FailureKind"/>: a scheduled charge is retried on its schedule, or handed to the
    /// payer when the payment method can't be charged any more.
    /// </summary>
    /// <param name="payment">The payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PaymentResolutionResult> FailedAsync(PaymentResolutionContext payment, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reports that a payment that had cleared was returned by the payer's bank. The return is saved on the payment, a
    /// payment issue is recorded for a person, and <c>IPaymentEvent.PaymentReturnedAsync</c> is raised, which takes the
    /// payment back on the transactions it paid. The result is <see cref="PaymentResolutionStatus.Applied"/> only when the
    /// return is stored, and <see cref="PaymentResolutionStatus.TryAgain"/> when it couldn't be.
    /// </summary>
    /// <param name="payment">The payment, with the reason of the return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<PaymentResolutionResult> ReturnedAsync(PaymentResolutionContext payment, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks the providers about the open payments of a checkout again, completes or fails it, and lets a scheduled charge
    /// waiting for one of them go on. A payment whose outcome stays unknown for too long is recorded as a payment issue.
    /// </summary>
    /// <param name="sessionId">The checkout.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<CheckoutCompletionResult> CheckAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Posts the returns that were saved but not posted everywhere, because the process stopped or a handler failed.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many returns were posted.</returns>
    Task<int> PostWaitingReturnsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Names a payment a provider reports on, by the attempt's own identifier when the provider keeps it, or by the provider's
/// reference.
/// </summary>
public sealed class PaymentResolutionContext
{
    /// <summary>
    /// Gets or sets the identifier of the payment attempt. It exists before the provider is asked, so it is the safer one
    /// to keep with the provider's payment.
    /// </summary>
    public string PaymentAttemptId { get; set; }

    /// <summary>
    /// Gets or sets the key of the provider. Needed with <see cref="ProviderReference"/>.
    /// </summary>
    public string ProviderKey { get; set; }

    /// <summary>
    /// Gets or sets the provider's reference of the payment, when <see cref="PaymentAttemptId"/> is not known.
    /// </summary>
    public string ProviderReference { get; set; }

    /// <summary>
    /// Gets or sets what can be done about a return, one of <c>PaymentFailureKinds</c> or the provider's own kind.
    /// </summary>
    public string FailureKind { get; set; }

    /// <summary>
    /// Gets or sets the code of a return, such as <c>R01</c>, at most 32 characters.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets why the payment was returned, worded for a person.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets when the payment was returned, in UTC, when the provider said. Now when it is not set.
    /// </summary>
    public DateTime? OccurredUtc { get; set; }
}

/// <summary>
/// What came of a provider's report on a payment.
/// </summary>
public sealed class PaymentResolutionResult
{
    /// <summary>
    /// Gets or sets what came of it.
    /// </summary>
    public PaymentResolutionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the payment attempt it was about, when one was found.
    /// </summary>
    public string PaymentAttemptId { get; set; }

    /// <summary>
    /// Gets whether the report was dealt with, so the provider needn't deliver it again.
    /// </summary>
    public bool IsHandled
        => Status is PaymentResolutionStatus.Applied or PaymentResolutionStatus.AlreadyApplied or PaymentResolutionStatus.Ignored;
}

/// <summary>
/// What came of a provider's report on a payment.
/// </summary>
public enum PaymentResolutionStatus
{
    /// <summary>
    /// The payment was recorded as reported.
    /// </summary>
    Applied,

    /// <summary>
    /// The payment had been recorded as reported before; nothing changed.
    /// </summary>
    AlreadyApplied,

    /// <summary>
    /// The report is older than what is known of the payment, such as "cleared" after it was returned; nothing changed.
    /// </summary>
    Ignored,

    /// <summary>
    /// The payment isn't known (yet): the report may have come before the charge call returned. Report it again later.
    /// </summary>
    NotFound,

    /// <summary>
    /// The payment is being worked on, or the provider's own record doesn't say the same yet. Report it again later.
    /// </summary>
    TryAgain,
}
