using CrestApps.OrchardCore.Payments;

namespace CrestApps.OrchardCore.Transactions.Models;

/// <summary>
/// A payment a gateway took after the moment a site was restored to, so the site has no record of it.
/// </summary>
public sealed class RestoredPayment
{
    /// <summary>
    /// Gets the identifier the payment attempt had.
    /// </summary>
    public string PaymentAttemptId { get; init; }

    /// <summary>
    /// Gets the identifier of the checkout session the attempt belonged to.
    /// </summary>
    public string SessionId { get; init; }

    /// <summary>
    /// Gets what the payment was for, such as <see cref="TransactionsConstants.ReferenceTypes.Transaction"/>.
    /// </summary>
    public string ReferenceType { get; init; }

    /// <summary>
    /// Gets the identifier of what the payment was for.
    /// </summary>
    public string ReferenceId { get; init; }

    /// <summary>
    /// Gets the key of the payment provider.
    /// </summary>
    public string ProviderKey { get; init; }

    /// <summary>
    /// Gets the provider's reference of the payment.
    /// </summary>
    public string ProviderReference { get; init; }

    /// <summary>
    /// Gets whether the provider took real money.
    /// </summary>
    public GatewayMode GatewayMode { get; init; }

    /// <summary>
    /// Gets the amount that was paid, tax included and without a surcharge of the payment method.
    /// </summary>
    public decimal Amount { get; init; }

    /// <summary>
    /// Gets the currency.
    /// </summary>
    public string Currency { get; init; }

    /// <summary>
    /// Gets whether the payer wasn't there, such as for a saved card that is charged when an invoice is due.
    /// </summary>
    public bool IsOffSession { get; init; }

    /// <summary>
    /// Gets when it was paid.
    /// </summary>
    public DateTime PaidUtc { get; init; }
}
