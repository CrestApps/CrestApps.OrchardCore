using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Starts <see cref="TicketEmailReceivedEvent"/> once the e-mail is committed to its ticket.
/// </summary>
internal sealed class TicketEmailWorkflowObserver : ITicketEmailObserver
{
    public Task ReceivedAsync(ContentItem ticket, string addressId, string sender, TicketEmailKind kind, CancellationToken cancellationToken = default)
    {
        var part = ticket.GetOrCreate<TicketPart>();
        var input = new Dictionary<string, object>
        {
            ["TicketId"] = ticket.ContentItemId,
            ["Number"] = part?.Number,
            ["DeskId"] = part?.DeskId,
            ["AddressId"] = addressId,
            ["Sender"] = sender,
            ["Kind"] = kind.ToString(),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(TicketsEmailConstants.Events.EmailReceived, input, ticket.ContentItemId));

        return Task.CompletedTask;
    }
}
