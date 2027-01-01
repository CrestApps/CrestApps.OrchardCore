namespace CrestApps.OrchardCore.Orders.Core.Models;

/// <summary>
/// An order that was placed for no account and is its payer's for now: what it goes back to when someone else pays it.
/// </summary>
public sealed class OrderPayersAccount
{
    /// <summary>
    /// Gets or sets the purchase order number the order had before, if any.
    /// </summary>
    public string PurchaseOrderNumber { get; set; }

    /// <summary>
    /// Gets or sets whether the store sent the order to nobody when the account was asked to approve it: it was only a checkout
    /// of the payer's, so it ends when the account rejects it.
    /// </summary>
    public bool IsOnlyACheckout { get; set; }

    /// <summary>
    /// Gets or sets whether the payment of the order that began last is of someone who doesn't buy for the account. The order
    /// leaves the account when that payment completes, and is still the account's when it doesn't.
    /// </summary>
    public bool IsPaidByAnother { get; set; }
}
