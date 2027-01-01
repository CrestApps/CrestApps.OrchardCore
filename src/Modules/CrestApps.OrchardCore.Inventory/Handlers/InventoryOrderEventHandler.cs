using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Inventory.Handlers;

/// <summary>
/// Holds stock for an order when it is made, sells it when the order is paid, and lets it go when the order is
/// canceled. A paid order sold without the units to cover it (its hold ran out and someone else bought them) is recorded
/// under Commerce > Payment Issues, so staff get more in or refund it.
/// </summary>
public sealed class InventoryOrderEventHandler : OrderEventHandlerBase
{
    private readonly IInventoryService _inventory;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IPaymentIssueRecorder _paymentIssues;

    internal readonly IStringLocalizer S;

    public InventoryOrderEventHandler(
        IInventoryService inventory,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<InventoryOrderEventHandler> stringLocalizer,
        IPaymentIssueRecorder paymentIssues = null)
    {
        _inventory = inventory;
        _siteService = siteService;
        _clock = clock;
        _paymentIssues = paymentIssues;
        S = stringLocalizer;
    }

    public override async Task CreatedAsync(OrderCreatedContext context, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<InventorySettings>();
        var expires = _clock.UtcNow.AddMinutes(Math.Max(1, settings.HoldMinutes));

        var result = await _inventory.ReserveAsync(context.Order.ItemId, ToRequests(context.Order), expires, cancellationToken);

        foreach (var shortage in result.Shortages)
        {
            context.Refuse(shortage.Available > 0
                ? S["Only {0} of {1} left. Lower the quantity to check out.", shortage.Available, shortage.Item.Title]
                : S["{0} is out of stock. Remove it to check out.", shortage.Item.Title]);
        }
    }

    // In the checkout's unit of work: when another sale of the same item commits first, the completion rolls back and
    // the checkout retries it, and selling again changes nothing.
    // What was sold over what was left, because the order was paid after its hold ran out and the units were gone, is
    // reported so staff are told, and recorded as a payment issue so it stays listed until someone deals with it.
    public override async Task PaidAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
    {
        var result = await _inventory.CommitAsync(context.Order.ItemId, ToRequests(context.Order), cancellationToken);

        if (result.Shortages is not { Count: > 0 } shortages)
        {
            return;
        }

        foreach (var shortage in shortages)
        {
            context.ReportOversold(S["{0}: sold {1} with {2} available", shortage.Item.Title, shortage.Requested, shortage.Available]);
        }

        if (_paymentIssues is null)
        {
            return;
        }

        var order = context.Order;
        var items = string.Join(", ", shortages.Select(shortage => S["{0} ({1} sold, {2} were left)", shortage.Item.Title, shortage.Requested, shortage.Available].Value));

        await _paymentIssues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.SoldWithoutStock,
            Message = S["Order {0} was paid after its stock hold ran out, and other orders had taken the units meanwhile: {1}. It was sold anyway, so the stock count is below zero. Receive more under Commerce > Inventory, or cancel and refund the order.", order.OrderNumber, items],
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = order.ItemId,
            Amount = order.Total,
            Currency = order.Currency,
        }, cancellationToken);
    }

    public override async Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
    {
        await _inventory.ReleaseAsync(context.Order.ItemId, $"The order was canceled: {context.Reason}.", cancellationToken);

        if (context.Restock)
        {
            await _inventory.RestockAsync(context.Order.ItemId, S["Order {0} was canceled.", context.Order.OrderNumber], actor: null, cancellationToken);
        }
    }

    public override async Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
    {
        if (context.Restock)
        {
            await _inventory.RestockAsync(context.Order.ItemId, S["Order {0} was refunded.", context.Order.OrderNumber], actor: null, cancellationToken);
        }
    }

    // The new lines are held instead of the old: all of them or, short of stock, none, and the old hold stays.
    public override async Task LinesChangedAsync(OrderLinesChangedContext context, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<InventorySettings>();
        var expires = _clock.UtcNow.AddMinutes(Math.Max(1, settings.HoldMinutes));

        await _inventory.ReleaseAsync(context.Order.ItemId, "The order's items changed.", cancellationToken);

        var result = await _inventory.ReserveAsync(context.Order.ItemId, ToRequests(context.Order), expires, cancellationToken);

        foreach (var shortage in result.Shortages)
        {
            context.Refuse(shortage.Available > 0
                ? S["Only {0} of {1} left.", shortage.Available, shortage.Item.Title]
                : S["{0} is out of stock.", shortage.Item.Title]);
        }
    }

    public override async Task ReturnedAsync(OrderReturnedContext context, CancellationToken cancellationToken = default)
    {
        var lines = context.Lines.Where(line => line.Restock && line.Quantity > 0).ToArray();

        if (lines.Length == 0)
        {
            return;
        }

        var requests = lines.SelectMany(returned => returned.Line.BundleItems is { Count: > 0 } items
            ? items.Select(item => new StockRequest(item.ContentItemId, null, Math.Max(1, item.Quantity) * returned.Quantity))
            : [new StockRequest(returned.Line.ContentItemId, returned.Line.VariantId, returned.Quantity)]);

        await _inventory.RestockAsync(
            context.Order.ItemId,
            requests,
            context.LocationId,
            S["Return {0} of order {1}", context.Return.Number, context.Order.OrderNumber],
            context.ActorId is null && context.ActorName is null ? null : new StockActor(context.ActorId, context.ActorName),
            cancellationToken);
    }

    // A bundle holds and sells its parts, so many units of each as the bundles hold. An order fulfilled from a
    // location, such as the shop it's picked up at, would rather its units came from there.
    internal static IEnumerable<StockRequest> ToRequests(Order order)
    {
        var locationId = order.LocationId ?? order.Shipping?.LocationId;

        return order.Lines.SelectMany(line => line.BundleItems is { Count: > 0 } items
            ? items.Select(item => new StockRequest(item.ContentItemId, null, Math.Max(1, item.Quantity) * line.Quantity, locationId))
            : [new StockRequest(line.ContentItemId, line.VariantId, line.Quantity, locationId)]);
    }
}
