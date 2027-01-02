using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Says who gets a public reply, for a person who decides about it.
/// </summary>
internal static class TicketRequesterNames
{
    /// <summary>
    /// Gets the name of a ticket's requester.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="parties">The names of people and businesses.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name, the e-mail address, or <see langword="null"/> when neither is known.</returns>
    public static async Task<string> GetAsync(TicketPart ticket, IPartyDirectory parties, CancellationToken cancellationToken)
    {
        var name = ticket.RequesterContact?.Name ?? ticket.RequesterContact?.Email;

        if (string.IsNullOrEmpty(name) && !ticket.Requester.IsEmpty)
        {
            name = await parties.GetNameAsync(ticket.Requester, cancellationToken);
        }

        return string.IsNullOrEmpty(name)
            ? null
            : name;
    }
}
