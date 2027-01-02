using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// The desks a user may open a ticket on for someone. Opening one is replying on a desk, so it takes that permission.
/// </summary>
internal sealed class TicketCreateDesks
{
    private readonly ICatalog<TicketDesk> _desks;
    private readonly IAuthorizationService _authorizationService;

    public TicketCreateDesks(ICatalog<TicketDesk> desks, IAuthorizationService authorizationService)
    {
        _desks = desks;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Gets the desks.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The desks the user may open tickets on, by name.</returns>
    public async Task<List<TicketDesk>> GetAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var desks = new List<TicketDesk>();

        foreach (var desk in (await _desks.GetAllAsync(cancellationToken)).OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (await _authorizationService.AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Reply, desk)))
            {
                desks.Add(desk);
            }
        }

        return desks;
    }

    /// <summary>
    /// Whether a desk takes tickets of a type: one that names no types takes them all.
    /// </summary>
    /// <param name="desk">The desk.</param>
    /// <param name="ticketType">The ticket type.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Takes(TicketDesk desk, string ticketType)
        => desk.TicketTypes.Count == 0 || desk.TicketTypes.Contains(ticketType ?? string.Empty, StringComparer.OrdinalIgnoreCase);
}
