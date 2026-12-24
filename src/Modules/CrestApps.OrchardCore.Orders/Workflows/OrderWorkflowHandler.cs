using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Orders.Workflows;

/// <summary>
/// Starts the order workflow events as orders are paid, canceled and refunded.
/// </summary>
internal sealed class OrderWorkflowHandler : OrderEventHandlerBase
{
    private readonly IWorkflowManager _workflowManager;

    public OrderWorkflowHandler(IWorkflowManager workflowManager)
    {
        _workflowManager = workflowManager;
    }

    public override Task PaidAsync(OrderPaidContext context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(OrderPaidEvent), context.Order, input => { });

    // A draft that never reached its checkout is canceled when its cart is checked out again; that isn't news.
    public override Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
        => context.Reason == OrderCancelReason.Replaced
            ? Task.CompletedTask
            : TriggerAsync(nameof(OrderCanceledEvent), context.Order, input =>
            {
                input["Reason"] = context.Reason.ToString();
                input["Note"] = context.Order.CancelNote;
            });

    public override Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(OrderRefundedEvent), context.Order, input =>
        {
            input["Amount"] = context.Refund.Amount;
            input["Reason"] = context.Refund.Reason;
            input["RefundedAmount"] = context.Order.RefundedAmount;
            input["FullyRefunded"] = context.Order.RefundStatus == OrderRefundStatus.Refunded;
        });

    // Started after the request, and only when the sale it reports was saved (see OrderOversoldReport).
    public override Task OversoldAsync(OrderOversoldContext context, CancellationToken cancellationToken = default)
    {
        if (ShellScope.Current is null)
        {
            return Task.CompletedTask;
        }

        var input = CreateInput(context.Order);
        input["Items"] = context.Items.ToArray();
        var orderId = context.Order.ItemId;
        var reportedUtc = context.Order.OversoldUtc;

        DeferredWork.Add("order_oversold_workflow", async scope =>
        {
            try
            {
                if (!await OrderOversoldReport.WasSavedAsync(scope.ServiceProvider, orderId, reportedUtc))
                {
                    return;
                }

                await scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(OrderOversoldEvent), input, correlationId: orderId);
            }
            catch (Exception ex)
            {
                scope.ServiceProvider.GetRequiredService<ILogger<OrderWorkflowHandler>>()
                    .LogError(ex, "The order oversold workflow event failed for the order '{OrderId}'.", orderId);
            }
        });

        return Task.CompletedTask;
    }

    private async Task TriggerAsync(string eventName, Order order, Action<Dictionary<string, object>> add)
    {
        var input = CreateInput(order);

        add(input);

        await _workflowManager.TriggerEventAsync(eventName, input, correlationId: order.ItemId);
    }

    private static Dictionary<string, object> CreateInput(Order order)
        => new()
        {
            ["Order"] = order,
            ["OrderId"] = order.ItemId,
            ["OrderNumber"] = order.OrderNumber,
            ["Total"] = order.Total,
            ["Currency"] = order.Currency,
            ["CustomerEmail"] = order.CustomerEmail,
        };
}
