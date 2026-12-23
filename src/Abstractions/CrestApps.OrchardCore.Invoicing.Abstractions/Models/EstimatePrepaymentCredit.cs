namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// A paid prepayment an estimate promises to deduct from the invoice made when it is accepted, such as an audit paid for
/// before the plan it led to.
/// </summary>
public sealed class EstimatePrepaymentCredit
{
    /// <summary>
    /// Gets or sets the prepayment invoice.
    /// </summary>
    public string InvoiceId { get; set; }

    /// <summary>
    /// Gets or sets the prepayment invoice's number, as the offer shows it.
    /// </summary>
    public string InvoiceNumber { get; set; }

    /// <summary>
    /// Gets or sets the amount deducted, in the estimate's currency.
    /// </summary>
    public decimal Amount { get; set; }
}
