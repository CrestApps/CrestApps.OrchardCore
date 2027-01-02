using System.Security.Claims;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Tells which desks a user may move a ticket to: those whose tickets they may view and edit.
/// </summary>
internal static class TicketDeskMoves
{
    /// <summary>
    /// Determines whether the user may move tickets to a desk.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="desk">The desk.</param>
    /// <param name="access">The service that tells which desks' tickets a user may view.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public static async Task<bool> MayMoveToAsync(
        ClaimsPrincipal user,
        TicketDesk desk,
        ITicketAccessService access,
        IAuthorizationService authorizationService,
        CancellationToken cancellationToken)
        => (await access.GetViewScopesAsync(user, cancellationToken)).ContainsKey(desk.ItemId)
            && await authorizationService.AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Edit, desk));
}
