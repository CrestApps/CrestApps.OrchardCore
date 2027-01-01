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
}
