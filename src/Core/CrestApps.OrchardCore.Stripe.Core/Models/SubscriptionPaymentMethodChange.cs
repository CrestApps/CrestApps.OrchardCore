namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// What Stripe did with the unpaid invoice of a subscription whose payment method was changed.
/// </summary>
public sealed class SubscriptionPaymentMethodChange
{
    /// <summary>
    /// Gets or sets the identifier of the invoice that was paid, or <see langword="null"/> when none was.
    /// </summary>
    public string PaidInvoiceId { get; set; }

    /// <summary>
    /// Gets or sets what was collected, tax included, in major currency units.
    /// </summary>
    public decimal AmountPaid { get; set; }

    /// <summary>
    /// Gets or sets the UTC start of the period the invoice bills.
    /// </summary>
    public DateTime PeriodStartUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC end of the period the invoice bills.
    /// </summary>
    public DateTime PeriodEndUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an unpaid invoice was tried and could not be collected.
    /// </summary>
    public bool PaymentFailed { get; set; }

    /// <summary>
    /// Gets or sets the page of Stripe where the customer can pay the invoice that could not be collected.
    /// </summary>
    public string InvoiceUrl { get; set; }
}
