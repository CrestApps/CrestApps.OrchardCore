namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Is told when the card-testing protection first blocks card payments from a network, a customer, an IPv6 site or an
/// agent platform, or when declines across the store reach the store-wide limit. The Audit Trail integration records it.
/// A handler that throws is logged and never stops the decline from being counted.
/// </summary>
public interface IPaymentDeclineBlockHandler
{
    /// <summary>
    /// Called once, by the decline that reached the limit, even when declines arrive in parallel.
    /// </summary>
    /// <param name="block">What was blocked.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task BlockedAsync(PaymentDeclineBlock block, CancellationToken cancellationToken = default);
}
