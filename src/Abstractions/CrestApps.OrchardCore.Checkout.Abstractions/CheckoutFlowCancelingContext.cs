namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// The context raised while a checkout is being canceled, before it is saved as canceled.
/// </summary>
public sealed class CheckoutFlowCancelingContext : CheckoutFlowContextBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CheckoutFlowCancelingContext"/> class.
    /// </summary>
    /// <param name="flow">The checkout flow being canceled.</param>
    /// <param name="reason">Why it is canceled, as the caller gave it.</param>
    public CheckoutFlowCancelingContext(CheckoutFlow flow, string reason)
        : base(flow)
    {
        Reason = reason;
    }

    /// <summary>
    /// Gets why the checkout is canceled, as the caller gave it.
    /// </summary>
    public string Reason { get; }
}
