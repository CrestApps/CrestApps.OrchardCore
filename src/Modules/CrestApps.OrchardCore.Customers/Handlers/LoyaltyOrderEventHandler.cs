using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Customers.Handlers;

/// <summary>
/// Gives a signed-in buyer points for an order once its money is in, and takes them back when it's canceled or refunded.
/// </summary>
internal sealed class LoyaltyOrderEventHandler : OrderEventHandlerBase
{
    private readonly ICustomerStore _customerStore;
    private readonly ILoyaltyStore _store;
    private readonly LoyaltyService _loyalty;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOrderStore _orderStore;

    internal readonly IStringLocalizer S;

    // The order service raises the events this handles, so it's resolved when an event comes, not injected.
    public LoyaltyOrderEventHandler(
        ICustomerStore customerStore,
        ILoyaltyStore store,
        LoyaltyService loyalty,
        IServiceProvider serviceProvider,
        IStringLocalizer<LoyaltyOrderEventHandler> stringLocalizer,
        IOrderStore orderStore)
    {
        _customerStore = customerStore;
        _store = store;
        _loyalty = loyalty;
        _serviceProvider = serviceProvider;
        _orderStore = orderStore;
        S = stringLocalizer;
    }

    public override Task PaidAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
        => AwardLater(context.Order);

    // An order paid later earned nothing while it was owed.
    public override Task PaymentSettledAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
        => AwardLater(context.Order);

    private static Task AwardLater(Order order)
    {
        if (!order.IsPaymentCollected || order.IsTestPayment)
        {
            return Task.CompletedTask;
        }

        var orderId = order.ItemId;

        // Points are given once the order is saved, in a scope of their own: a balance changes under its own lock and
        // commits, which inside a checkout's completion would commit the checkout halfway.
        DeferredWork.Add("loyalty_award", scope => scope.ServiceProvider.GetRequiredService<LoyaltyOrderEventHandler>().AwardAsync(orderId));

        return Task.CompletedTask;
    }

    internal async Task AwardAsync(string orderId, CancellationToken cancellationToken = default)
    {
        if (await _orderStore.FindByIdAsync(orderId, cancellationToken) is not { Status: OrderStatus.Paid, IsPaymentCollected: true } order)
        {
            return;
        }

        if (await FindCustomerIdAsync(order, cancellationToken) is not { } customerId)
        {
            return;
        }

        // Paid is raised once per order, but points are never given twice for one.
        if ((await _store.FindByCustomerAsync(customerId, cancellationToken))?.Activity?.Any(activity => activity.OrderId == order.ItemId && activity.Kind == LoyaltyActivityKind.Earned) == true)
        {
            return;
        }

        var settings = await _loyalty.GetSettingsAsync();
        var points = LoyaltyService.GetPointsFor(order, settings);
        var total = order.Total ?? order.Subtotal;

        // What was refunded before the points were given earns none, as a refund after it takes its share back.
        if (order.RefundedAmount > 0m && total > 0m)
        {
            points -= (int)Math.Round(points * Math.Min(1m, order.RefundedAmount / total), MidpointRounding.AwayFromZero);
        }

        if (points <= 0 || await _loyalty.ChangeAsync(customerId, points, LoyaltyActivityKind.Earned, S["Earned with order {0}", order.OrderNumber], orderId: order.ItemId, cancellationToken: cancellationToken) is null)
        {
            return;
        }

        await _serviceProvider.GetRequiredService<IOrderService>().AddNoteAsync(order, S["The buyer earned {0} {1} points.", points, settings.ProgramName], OrderNoteKind.Event, null, cancellationToken);
    }

    public override Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
        => TakeBackAsync(context.Order, fraction: 1m, cancellationToken);

    public override Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
    {
        var order = context.Order;

        if (context.Refund is not { } refund)
        {
            return Task.CompletedTask;
        }

        // The points still held are for what wasn't refunded before, some of it perhaps before the points were given. So
        // this refund takes its part of what was left, and the one that gives the rest back takes every point.
        var left = (order.Total ?? order.Subtotal) - Math.Max(0m, order.RefundedAmount - refund.Amount);

        return (order.Total ?? order.Subtotal) <= 0m
            ? Task.CompletedTask
            : TakeBackAsync(order, left <= 0m ? 1m : Math.Min(1m, refund.Amount / left), cancellationToken);
    }

    // Takes back a part of the points the order still holds.
    private async Task TakeBackAsync(Order order, decimal fraction, CancellationToken cancellationToken)
    {
        if (await FindCustomerIdAsync(order, cancellationToken) is not { } customerId ||
            await _store.FindByCustomerAsync(customerId, cancellationToken) is not { } account)
        {
            return;
        }

        var earned = account.GetEarnedFor(order.ItemId);
        var points = Math.Min(earned, fraction >= 1m ? earned : (int)Math.Round(earned * fraction, MidpointRounding.AwayFromZero));

        if (points <= 0)
        {
            return;
        }

        await _loyalty.ChangeAsync(customerId, -points, LoyaltyActivityKind.Reversed, S["Taken back with order {0}", order.OrderNumber], orderId: order.ItemId, cancellationToken: cancellationToken);
    }

    private async Task<string> FindCustomerIdAsync(Order order, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(order?.UserId)
            ? null
            : (await _customerStore.FindByUserIdAsync(order.UserId, cancellationToken))?.ItemId;
}
