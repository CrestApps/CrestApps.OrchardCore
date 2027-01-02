namespace CrestApps.OrchardCore.Checkout.Core.Models;

/// <summary>
/// What the payment that holds a record, such as an order, may still do.
/// </summary>
public enum CheckoutPaymentHoldState
{
    /// <summary>
    /// It takes no money any more.
    /// </summary>
    Free,

    /// <summary>
    /// It took the money, or is being made right now.
    /// </summary>
    Held,

    /// <summary>
    /// It was begun, and the provider hasn't said how it ended.
    /// </summary>
    Unfinished,
}
