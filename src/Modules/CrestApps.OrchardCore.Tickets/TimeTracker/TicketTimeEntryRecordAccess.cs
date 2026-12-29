using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.TimeTracker;

/// <summary>
/// Lets a person log time on a ticket only as the ticket's own <b>Log time</b> form does: they may reply to it, it is not
/// closed, and its desk records time.
/// </summary>
internal sealed class TicketTimeEntryRecordAccess : ITimeEntryRecordAccess
{
    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly TicketTime _time;

    internal readonly IStringLocalizer S;

    public TicketTimeEntryRecordAccess(
        ITicketService tickets,
        ITicketAccessService access,
        TicketTime time,
        IStringLocalizer<TicketTimeEntryRecordAccess> stringLocalizer)
    {
        _tickets = tickets;
        _access = access;
        _time = time;
        S = stringLocalizer;
    }

    public async Task<string> FindRefusalAsync(ClaimsPrincipal user, RecordRef record, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(record.Kind, TicketsConstants.RecordKind, StringComparison.Ordinal))
        {
            return null;
        }

        if (await _tickets.GetAsync(record.Id) is not { } ticket
            || !await _access.CanAsync(user, ticket, TicketOperation.Reply, cancellationToken))
        {
            return S["You can't log time on this ticket."];
        }

        if (ticket.GetOrCreate<TicketPart>().ClosedUtc.HasValue)
        {
            return S["The ticket is closed, so no time can be logged on it."];
        }

        return await _time.StageIdAsync(ticket) is null
            ? S["This ticket's desk doesn't record time."]
            : null;
    }
}
