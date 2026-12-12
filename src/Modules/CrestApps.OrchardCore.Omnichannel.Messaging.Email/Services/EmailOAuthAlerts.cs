using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// Tells the site's administrators, through Orchard Core Notifications when that feature is on, that an address's OAuth
/// sign-in stopped working and its mailbox is no longer read, and starts the <c>EmailSignInStoppedEvent</c> workflow
/// event when Workflows is on. The notice names the address and the reason, never a token.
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

    private const string AdministratorRole = "Administrator";

    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public EmailOAuthAlerts(IServiceProvider services, IStringLocalizer<EmailOAuthAlerts> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    public async Task SignInDisabledAsync(string addressId, string reason, CancellationToken cancellationToken = default)
    {
        var address = await _services.GetRequiredService<IOmnichannelChannelEndpointManager>().FindByIdAsync(addressId, cancellationToken);
        var value = address?.Value ?? addressId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetService<IWorkflowManager>()?.TriggerEventAsync(
            WorkflowEventName,
            new Dictionary<string, object>
            {
                ["AddressId"] = addressId,
                ["ServiceAddress"] = value,
                ["Reason"] = reason,
            },
            addressId) ?? Task.CompletedTask);

        if (_services.GetService<INotificationService>() is not { } notifications || _services.GetService<UserManager<IUser>>() is not { } users)
        {
            return;
        }

        foreach (var user in await users.GetUsersInRoleAsync(AdministratorRole))
        {
            await notifications.SendAsync(user, new NotificationMessage
            {
                Subject = S["The mailbox of {0} is no longer read", value],
                Summary = S["The OAuth sign-in of the email address {0} stopped working ({1}), so its mail is no longer received and it cannot send through its mail server. Open the address and sign in again.", value, reason],
                Type = NotificationType,
                ReferenceId = addressId,
            }, cancellationToken);
        }
    }
}
