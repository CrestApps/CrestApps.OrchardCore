using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.Tickets.TimeTracker;

/// <summary>
/// Saves time that something else logs on a ticket, such as an accepted time suggestion, as the ticket's own time.
/// </summary>
internal sealed class TicketTimeEntryRecordOwner : ITimeEntryRecordOwner
{
    public string RecordKind => TicketsConstants.RecordKind;

    public Task FillAsync(TimeEntry entry, string recordId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        entry.Source = TimeTrackerConstants.Sources.Ticket;
        entry.SourceRef = TicketTime.SourceRefOf(recordId);

        return Task.CompletedTask;
    }
}
