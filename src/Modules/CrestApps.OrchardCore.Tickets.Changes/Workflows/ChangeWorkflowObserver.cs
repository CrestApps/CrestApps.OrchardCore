using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Starts the change events after a change moves.
/// </summary>
internal sealed class ChangeWorkflowObserver : IChangeObserver
{
    public Task StateChangedAsync(ContentItem ticket, ChangeState from, ChangeState to, CancellationToken cancellationToken = default)
    {
        var change = ticket.GetOrCreate<ChangePart>();
        var part = ticket.GetOrCreate<TicketPart>();
        var input = new Dictionary<string, object>
        {
            ["TicketId"] = ticket.ContentItemId,
            ["Number"] = part.Number,
            ["DeskId"] = part.DeskId,
            ["ChangeType"] = change.Type.ToString(),
            ["Risk"] = change.Risk.ToString(),
            ["From"] = from.ToString(),
            ["State"] = to.ToString(),
            ["ApprovalOutcome"] = change.ApprovalOutcome.ToString(),
        };
        var names = new List<string> { TicketsCmdbConstants.Events.ChangeStateChanged };

        switch (to)
        {
            case ChangeState.Assessment:
                names.Add(TicketsCmdbConstants.Events.ChangeSubmitted);
                break;
            case ChangeState.Approved:
                names.Add(TicketsCmdbConstants.Events.ChangeApproved);
                break;
            case ChangeState.Rejected:
                names.Add(TicketsCmdbConstants.Events.ChangeRejected);
                break;
            case ChangeState.Implemented:
                names.Add(TicketsCmdbConstants.Events.ChangeImplemented);
                break;
            case ChangeState.BackedOut:
                names.Add(TicketsCmdbConstants.Events.ChangeBackedOut);
                break;
        }

        ShellScope.AddDeferredTask(async scope =>
        {
            var workflows = scope.ServiceProvider.GetRequiredService<IWorkflowManager>();

            foreach (var name in names)
            {
                await workflows.TriggerEventAsync(name, input, ticket.ContentItemId);
            }
        });

        return Task.CompletedTask;
    }
}
