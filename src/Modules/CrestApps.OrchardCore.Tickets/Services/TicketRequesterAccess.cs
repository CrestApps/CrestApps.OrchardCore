using System.Security.Claims;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Says whom a user may open a ticket for: the same people and organizations the party picker finds for them. Anyone else is
/// neither taken as the requester nor named on the form, so a guessed id tells nothing about its owner.
/// </summary>
internal sealed class TicketRequesterAccess
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IPartyDirectory _parties;
    private readonly PartySourceOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketRequesterAccess"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="parties">The party directory.</param>
    /// <param name="options">The kinds of parties there are.</param>
    public TicketRequesterAccess(
        IAuthorizationService authorizationService,
        IPartyDirectory parties,
        IOptions<PartySourceOptions> options)
    {
        _authorizationService = authorizationService;
        _parties = parties;
        _options = options.Value;
    }

    /// <summary>
    /// Says whether a user may open a ticket for a party.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="requester">The party, or an empty one for no requester.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns><see langword="true"/> when there is no requester, or the user may search its kind and find it.</returns>
    public async Task<bool> MayChooseAsync(ClaimsPrincipal user, PartyRef requester, CancellationToken cancellationToken = default)
        => requester.IsEmpty
            || (_options.Kinds.TryGetValue(requester.Kind, out var descriptor)
                && descriptor.SearchPermission is not null
                && await _authorizationService.AuthorizeAsync(user, descriptor.SearchPermission)
                && (_parties.GetSource(requester.Kind) is not { } source || await source.CanFindAsync(requester.Id, user, cancellationToken)));
}
