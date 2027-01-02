using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Starts <see cref="EmailQuarantinedEvent"/> and <see cref="QuarantinedEmailDecidedEvent"/> once the request's work is
/// committed. The input names the email and its cause, never its body.
/// </summary>
internal sealed class EmailQuarantineWorkflowObserver : IEmailQuarantineObserver
{
    public Task QuarantinedAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EmailQuarantinedEvent), item);

    public Task DecidedAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(QuarantinedEmailDecidedEvent), item);

    private static Task TriggerAsync(string eventName, EmailQuarantineItem item)
    {
        var input = new Dictionary<string, object>
        {
            ["QuarantineItemId"] = item.ItemId,
            ["AddressId"] = item.AddressId,
            ["ServiceAddress"] = item.ServiceAddress,
            ["Sender"] = item.Sender,
            ["Subject"] = item.Subject,
            ["Cause"] = item.Cause,
            ["Status"] = item.Status.ToString(),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, item.ItemId));

        return Task.CompletedTask;
    }
}
