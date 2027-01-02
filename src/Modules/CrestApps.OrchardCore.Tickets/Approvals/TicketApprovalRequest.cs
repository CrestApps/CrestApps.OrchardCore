using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;

namespace CrestApps.OrchardCore.Tickets.Approvals;

/// <summary>
/// Reads what an approver decides on.
/// </summary>
internal static class TicketApprovalRequest
{
    /// <summary>
    /// Gets the request as the requester wrote it: the ticket's first public message.
    /// </summary>
    /// <param name="timeline">The timeline service.</param>
    /// <param name="ticketId">The ticket's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The text, or <see langword="null"/> when the ticket has no message.</returns>
    public static async Task<string> GetTextAsync(ITimelineService timeline, string ticketId, CancellationToken cancellationToken)
    {
        var query = new TimelineQuery { Subject = new RecordRef(TicketsConstants.RecordKind, ticketId), Kinds = [TicketsConstants.EntryKinds.Reply], Take = 1 };
        var page = await timeline.ListAsync(query, cancellationToken);

        if (page.Total > 1)
        {
            query.Skip = page.Total - 1;
            page = await timeline.ListAsync(query, cancellationToken);
        }

        return page.Entries.Count > 0 ? page.Entries[0].Body : null;
    }
}
