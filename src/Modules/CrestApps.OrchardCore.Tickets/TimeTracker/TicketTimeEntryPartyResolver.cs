using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.TimeTracker;

/// <summary>
/// Bills time logged on a ticket that is charged to nothing to the ticket's account.
/// </summary>
internal sealed class TicketTimeEntryPartyResolver : ITimeEntryPartyResolver
{
    private static readonly string _sourceRefPrefix = TicketTime.SourceRefOf(string.Empty);

    private readonly IContentManager _contentManager;

    public TicketTimeEntryPartyResolver(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    public async Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.Equals(entry.Source, TimeTrackerConstants.Sources.Ticket, StringComparison.Ordinal)
            || entry.SourceRef?.StartsWith(_sourceRefPrefix, StringComparison.Ordinal) != true
            || await _contentManager.GetAsync(entry.SourceRef[_sourceRefPrefix.Length..]) is not { } ticket
            || ticket.GetOrCreate<TicketPart>().AccountId is not { Length: > 0 } accountId)
        {
            return default;
        }

        return new RecordRef(PartyKinds.Account, accountId);
    }
}
