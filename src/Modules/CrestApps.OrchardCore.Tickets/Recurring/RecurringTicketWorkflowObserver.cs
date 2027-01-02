using System.Globalization;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Starts the Recurring Ticket Created and Skipped events after a schedule's run commits.
/// </summary>
internal sealed class RecurringTicketWorkflowObserver : IRecurringTicketObserver
{
    public Task CreatedAsync(RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecurringTicketCreatedEvent), schedule, occurrence, occurrence.TicketId);

    public Task SkippedAsync(RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecurringTicketSkippedEvent), schedule, occurrence, schedule.LastTicketId);

    private static Task TriggerAsync(string name, RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, string ticketId)
    {
        var input = new Dictionary<string, object>
        {
            ["ScheduleId"] = schedule.ItemId,
            ["Name"] = schedule.Name,
            ["TicketId"] = ticketId,
            ["Occurrence"] = occurrence.Occurrence.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, schedule.ItemId));

        return Task.CompletedTask;
    }
}
