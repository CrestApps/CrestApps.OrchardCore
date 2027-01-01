namespace CrestApps.OrchardCore.Orders.Core.Models;

/// <summary>
/// What a business account's order holds of the account's monthly budget from the moment its payment began: the order
/// counts against the budget at this amount until it's paid, when its total counts instead, it's canceled, or the
/// checkout that was paying it ends unpaid.
/// </summary>
public sealed class OrderBudgetHold
{
    /// <summary>
    /// Gets or sets the total the payment began for, in <see cref="Currency"/>.
    /// </summary>
    public decimal Amount { get; set; }

    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets when the payment began and the budget was checked.
    /// </summary>
    public DateTime HeldUtc { get; set; }

    /// <summary>
    /// Gets or sets the checkout session whose payment began. The hold counts until that checkout ends, whichever checkout the
    /// order is opened in afterward. <see langword="null"/> on a hold made before it was kept.
    /// </summary>
    public string CheckoutSessionId { get; set; }

    /// <summary>
    /// Gets or sets whether <see cref="Order.AccountId"/> is only the account of who began this payment, for an order that was
    /// placed for no account. The order becomes that account's when the payment completes, and not when someone else pays it.
    /// </summary>
    public bool IsForPayersAccount { get; set; }
}
