using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// Tells the people who may manage the site's channel endpoints, through Orchard Core Notifications when that feature is
/// on, that an address's OAuth sign-in stopped working and its mailbox is no longer read, and starts the
/// <c>EmailSignInStoppedEvent</c> workflow event when Workflows is on. The notice names the address and the reason,
/// never a token, and links to the address.
/// </summary>
internal sealed class EmailOAuthAlerts : IEmailOAuthAlerts
{
    /// <summary>
    /// The notification type of the notice.
    /// </summary>
    public const string NotificationType = "EmailSignInStopped";

    /// <summary>
    /// The name of the workflow event.
    /// </summary>
    public const string WorkflowEventName = "EmailSignInStoppedEvent";

    private readonly IOmnichannelChannelEndpointManager _endpoints;
    private readonly IEnumerable<INotificationService> _notifications;
    private readonly IServiceProvider _services;
    private readonly AdminOptions _adminOptions;

    internal readonly IStringLocalizer S;

    public EmailOAuthAlerts(
        IOmnichannelChannelEndpointManager endpoints,
        IEnumerable<INotificationService> notifications,
        IServiceProvider services,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer<EmailOAuthAlerts> stringLocalizer)
    {
        _endpoints = endpoints;
        _notifications = notifications;
        _services = services;
        _adminOptions = adminOptions.Value;
        S = stringLocalizer;
    }

    public async Task SignInDisabledAsync(string addressId, string reason, CancellationToken cancellationToken = default)
    {
        var address = await _endpoints.FindByIdAsync(addressId, cancellationToken);
        var value = address?.Value ?? addressId;

        // The workflow starts once the request's work is committed, on a scope of its own.
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetService<IWorkflowManager>()?.TriggerEventAsync(
            WorkflowEventName,
            new Dictionary<string, object>
            {
                ["AddressId"] = addressId,
                ["ServiceAddress"] = value,
                ["Reason"] = reason,
            },
            addressId) ?? Task.CompletedTask);

        if (_notifications.FirstOrDefault() is not { } notifications)
        {
            return;
        }

        foreach (var user in await PermissionHolders.ListUsersAsync(_services, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            await notifications.SendAsync(user, new NotificationMessage
            {
                Subject = S["The mailbox of {0} is no longer read", value],
                Summary = S["The OAuth sign-in of the email address {0} stopped working ({1}), so its mail is no longer received and it cannot send through its mail server. Open the address and sign in again.", value, reason],
                Type = NotificationType,
                ReferenceId = addressId,
                Url = $"~/{_adminOptions.AdminUrlPrefix}/omnichannel/channel-endpoints/edit/{addressId}",
            }, cancellationToken);
        }
    }
}
