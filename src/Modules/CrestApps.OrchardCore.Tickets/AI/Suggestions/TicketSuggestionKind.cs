using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// The base of the ticket suggestion kinds: about a ticket, opened on the ticket's page.
/// </summary>
public abstract class TicketSuggestionKind : AISuggestionKindBase
{
    /// <inheritdoc/>
    public override string SubjectKind
        => TicketsConstants.RecordKind;

    /// <inheritdoc/>
    public override Permission ToolPermission
        => TicketsPermissions.ViewAssignedTickets;

    /// <inheritdoc/>
    public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
        => subject.IsEmpty
            ? null
            : new Dictionary<string, object>
            {
                ["area"] = TicketsConstants.Features.Tickets,
                ["controller"] = "Tickets",
                ["action"] = "Display",
                ["id"] = subject.Id,
            };

    /// <summary>
    /// The route of a ticket.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <returns>The route values.</returns>
    protected IDictionary<string, object> TicketRoute(string ticketId)
        => GetSubjectRoute(new RecordRef(TicketsConstants.RecordKind, ticketId));
}
