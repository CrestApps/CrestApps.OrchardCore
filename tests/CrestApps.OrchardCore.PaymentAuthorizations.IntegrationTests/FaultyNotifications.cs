using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Services;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.IntegrationTests;

/// <summary>
/// The person who can't be notified on purpose.
/// </summary>
public sealed class NotificationFaults
{
    /// <summary>
    /// Gets or sets the id of the user.
    /// </summary>
    public string FailsFor { get; set; }
}

/// <summary>
/// Orchard Core's notification service, failing where a test says so.
/// </summary>
public sealed class FaultyNotifications : INotificationService
{
    private readonly NotificationService _notifications;
    private readonly NotificationFaults _faults;

    public FaultyNotifications(
        IServiceProvider services,
        NotificationFaults faults)
    {
        _notifications = ActivatorUtilities.CreateInstance<NotificationService>(services);
        _faults = faults;
    }

    public Task<NotificationSendResult> SendAsync(object notify, INotificationMessage message, CancellationToken cancellationToken = default)
        => notify is User user && user.UserId == _faults.FailsFor
            ? throw new InvalidOperationException("The user can't be notified on purpose.")
            : _notifications.SendAsync(notify, message, cancellationToken);
}
