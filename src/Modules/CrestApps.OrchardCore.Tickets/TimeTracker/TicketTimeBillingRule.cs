using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.TimeTracker;

/// <summary>
/// Time logged on a ticket marked no charge or not billable is not billed, whatever its stage and whether or not the
/// ticket works under an agreement (the same tickets an agreement's usage leaves out).
/// </summary>
internal sealed class TicketTimeBillingRule : ITimeEntryBillingRule
{
    private static readonly string _sourceRefPrefix = TicketTime.SourceRefOf(string.Empty);

    private readonly IContentManager _contentManager;

    public TicketTimeBillingRule(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    public async Task<bool> IsBillableAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.Equals(entry.Source, TimeTrackerConstants.Sources.Ticket, StringComparison.Ordinal)
            || entry.SourceRef?.StartsWith(_sourceRefPrefix, StringComparison.Ordinal) != true
            || await _contentManager.GetAsync(entry.SourceRef[_sourceRefPrefix.Length..]) is not { } ticket)
        {
            return true;
        }

        return ticket.GetOrCreate<TicketPart>().BillingType is not (TicketBillingType.NoCharge or TicketBillingType.NotBillable);
    }
}
