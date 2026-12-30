using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Orders.Core.Services;

namespace CrestApps.OrchardCore.Marketplace.Handlers;

/// <summary>
/// Records what vendors earn once an order's money is in, and takes back their share when it's refunded.
/// </summary>
internal sealed class MarketplaceOrderEventHandler : OrderEventHandlerBase
{
    private readonly MarketplaceService _marketplace;

    public MarketplaceOrderEventHandler(MarketplaceService marketplace)
    {
        _marketplace = marketplace;
    }

    public override Task PaidAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
        => _marketplace.RecordSaleAsync(context.Order, cancellationToken);

    public override async Task PaymentSettledAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
    {
        if (await _marketplace.RecordSaleAsync(context.Order, cancellationToken) == 0)
        {
            return;
        }

        // A refund given while the order was still owed had no sale to take back from.
        foreach (var refund in context.Order.Refunds ?? [])
        {
            await _marketplace.RecordRefundAsync(context.Order, refund, cancellationToken);
        }
    }

    public override Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
        => _marketplace.RecordRefundAsync(context.Order, context.Refund, cancellationToken);
}
