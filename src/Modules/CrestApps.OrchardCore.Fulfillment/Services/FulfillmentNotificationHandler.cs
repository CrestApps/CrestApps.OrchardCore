using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Fulfillment.Core.Models;
using CrestApps.OrchardCore.Fulfillment.Core.Services;
using CrestApps.OrchardCore.Shipping;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;

namespace CrestApps.OrchardCore.Fulfillment.Services;

/// <summary>
/// Tells the people who ship orders, through Orchard's notification center, when an order sent to a fulfillment
/// partner needs them. One notice per person each time a request becomes Needs attention, linking to the order.
/// </summary>
public sealed class FulfillmentNotificationHandler : IFulfillmentRequestHandler
{
    private readonly IServiceProvider _serviceProvider;
    private readonly FulfillmentRequestText _text;
    private readonly IEnumerable<IFulfillmentProvider> _providers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FulfillmentNotificationHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, for the notification service, the roles and the users.</param>
    /// <param name="text">The sentences for request states.</param>
    /// <param name="providers">The fulfillment partners whose features are on, for their names.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FulfillmentNotificationHandler(
        IServiceProvider serviceProvider,
        FulfillmentRequestText text,
        IEnumerable<IFulfillmentProvider> providers,
        IStringLocalizer<FulfillmentNotificationHandler> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _text = text;
        _providers = providers;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the order page a notice links to, application-relative.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The URL.</returns>
    public static string OrderUrl(FulfillmentRequest request)
        => "~/Admin/orders/" + request.OrderId;

    /// <inheritdoc/>
    public async Task NeedsAttentionAsync(FulfillmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_serviceProvider.GetService<INotificationService>() is not { } notifications)
        {
            return;
        }

        var partner = _providers.FirstOrDefault(provider => provider.Name == request.ProviderName)?.DisplayName.Value ?? request.ProviderName;

        // The people allowed to ship orders: administrators, and every role granted the permission.
        foreach (var user in await PermissionHolders.ListUsersAsync(_serviceProvider, ShippingPermissions.FulfillOrders))
        {
            await notifications.SendAsync(user, new NotificationMessage
            {
                Subject = S["Order {0} needs attention", request.OrderNumber],
                Summary = S["Sending order {0} to {1} needs a person.", request.OrderNumber, partner],
                TextBody = _text.Reason(request),
                Url = OrderUrl(request),
                Type = FulfillmentConstants.NeedsAttentionNotificationType,
                ReferenceId = request.ItemId,
            }, cancellationToken);
        }
    }
}
