using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.TimeTracker;

/// <summary>
/// Gives time logged on a ticket that names no stage the stage its desk records ticket work in, so ticket time from any
/// source (the API, an AI tool, an import) counts toward the desk's categories. The work role is left to the person's
/// default.
/// </summary>
internal sealed class TicketTimeEntryDefaults : ITimeEntryDefaultsProvider
{
    private static readonly string _sourceRefPrefix = TicketTime.SourceRefOf(string.Empty);

    private readonly IContentManager _contentManager;
    private readonly ICatalog<TicketDesk> _desks;

    public TicketTimeEntryDefaults(IContentManager contentManager, ICatalog<TicketDesk> desks)
    {
        _contentManager = contentManager;
        _desks = desks;
    }

    public int Order => TimeEntryDefaultsOrder.Subject;

    public async Task<TimeEntryDefaults> GetDefaultsAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.IsNullOrEmpty(entry.StageId)
            || !string.Equals(entry.Source, TimeTrackerConstants.Sources.Ticket, StringComparison.Ordinal)
            || entry.SourceRef?.StartsWith(_sourceRefPrefix, StringComparison.Ordinal) != true
            || await _contentManager.GetAsync(entry.SourceRef[_sourceRefPrefix.Length..]) is not { } ticket
            || ticket.GetOrCreate<TicketPart>().DeskId is not { Length: > 0 } deskId
            || await _desks.FindByIdAsync(deskId, cancellationToken) is not { } desk
            || !desk.TryGet<TicketDeskTimeSettings>(out var settings)
            || string.IsNullOrEmpty(settings.StageId))
        {
            return null;
        }

        return new TimeEntryDefaults { StageId = settings.StageId };
    }
}
