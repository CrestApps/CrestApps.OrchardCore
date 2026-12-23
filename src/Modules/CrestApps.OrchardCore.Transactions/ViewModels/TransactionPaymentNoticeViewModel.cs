using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.ViewModels;

/// <summary>
/// What a payer is told about a payment that is being processed or that their bank returned.
/// </summary>
public class TransactionPaymentNoticeViewModel
{
    /// <summary>
    /// Gets or sets the payment being processed, or <see langword="null"/>.
    /// </summary>
    public PaymentAttempt InFlight { get; set; }

    /// <summary>
    /// Gets or sets the entry of the payment that was returned while the balance is still owed, or <see langword="null"/>.
    /// </summary>
    public TransactionEvent Returned { get; set; }

    /// <summary>
    /// Gets or sets the currency of the transaction.
    /// </summary>
    public string Currency { get; set; }
}
