namespace CrestApps.OrchardCore.Payments;

/// <summary>
/// Provides details about a payment that had cleared and was then given back to the payer by their bank, such as a bank
/// debit returned for insufficient funds days later. The money is gone, unlike a dispute, which is still being decided.
/// </summary>
public sealed class PaymentReturnedContext : PaymentEventContextBase
{
    /// <summary>
    /// Gets or sets the provider transaction id of the payment that was returned.
    /// </summary>
    public string OriginalTransactionId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the payment attempt that had cleared.
    /// </summary>
    public string PaymentAttemptId { get; set; }

    /// <summary>
    /// Gets or sets the checkout the payment was made in.
    /// </summary>
    public string CheckoutSessionId { get; set; }

    /// <summary>
    /// Gets or sets the amount given back, the whole payment.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets how much of the payment had been refunded before it was returned. The payer got that part twice.
    /// </summary>
    public decimal RefundedAmount { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="Amount"/>.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets what can be done about it, one of <see cref="PaymentFailureKinds"/> or a provider's own kind.
    /// </summary>
    public string FailureKind { get; set; }

    /// <summary>
    /// Gets or sets the provider's or the bank's code of the return, such as <c>R01</c>.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets why the payment was returned, in the provider's words.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets when the payment was returned, in UTC.
    /// </summary>
    public DateTime ReturnedUtc { get; set; }
}
