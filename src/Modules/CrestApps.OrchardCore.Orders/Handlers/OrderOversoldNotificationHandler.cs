using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;

namespace CrestApps.OrchardCore.Orders.Handlers;

/// <summary>
/// Tells the people who manage orders, in Orchard's notification center, when a paid order was sold over capacity, so
/// someone refunds the buyer or makes room.
/// </summary>
internal sealed class OrderOversoldNotificationHandler : OrderEventHandlerBase
{
    // Sent after the request, and only when the sale it reports was saved (see OrderOversoldReport).
    public override Task OversoldAsync(OrderOversoldContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (ShellScope.Current is null)
        {
            return Task.CompletedTask;
        }

        var orderId = context.Order.ItemId;
        var orderNumber = context.Order.OrderNumber;
        var reportedUtc = context.Order.OversoldUtc;
        var items = string.Join("; ", context.Items);

        DeferredWork.Add("order_oversold_notification", async scope =>
        {
            var services = scope.ServiceProvider;

            try
            {
                if (!await OrderOversoldReport.WasSavedAsync(services, orderId, reportedUtc))
                {
                    return;
                }

                await SendAsync(services, orderId, orderNumber, items);
            }
            catch (Exception ex)
            {
                services.GetRequiredService<ILogger<OrderOversoldNotificationHandler>>()
                    .LogError(ex, "Staff could not be told that order '{OrderId}' is sold over capacity.", orderId);
            }
        });

        return Task.CompletedTask;
    }

    internal static async Task SendAsync(IServiceProvider services, string orderId, string orderNumber, string items)
    {
        if (services.GetService<INotificationService>() is not { } notifications)
        {
            return;
        }

        var S = services.GetRequiredService<IStringLocalizer<OrderOversoldNotificationHandler>>();

        foreach (var user in await PermissionHolders.ListUsersAsync(services, OrderPermissions.ManageOrders))
        {
            await notifications.SendAsync(user, new NotificationMessage
            {
                Subject = S["Order {0} is sold over capacity", orderNumber],
                Summary = S["Order {0} was paid after what it held was taken.", orderNumber],
                TextBody = S["Order {0} was paid after its hold ended, when this was no longer available: {1}. The sale stands, so refund the buyer or make room.", orderNumber, items],
                Url = "~/Admin/orders/" + orderId,
                Type = OrderConstants.OversoldNotificationType,
                ReferenceId = orderId,
            });
        }
    }
}
