using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Boards;

/// <summary>
/// Makes the cards a board shows of tickets: who asked, who works on it, when it is due, and where it links to.
/// </summary>
public sealed class TicketBoardCards
{
    private readonly ICatalog<TicketStatus> _statuses;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly ITicketAccessService _access;
    private readonly IPartyDirectory _parties;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ITeamManager _teams;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardCards"/> class.
    /// </summary>
    /// <param name="statuses">The ticket statuses.</param>
    /// <param name="priorities">The ticket priorities.</param>
    /// <param name="desks">The desks.</param>
    /// <param name="access">What a user may do with a ticket.</param>
    /// <param name="parties">Names the requesters and assignees.</param>
    /// <param name="localClock">The viewer's clock.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="linkGenerator">The link generator.</param>
    /// <param name="httpContextAccessor">The current request.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="teams">The teams, when the Teams feature is on.</param>
    public TicketBoardCards(
        ICatalog<TicketStatus> statuses,
        ICatalog<TicketPriority> priorities,
        ICatalog<TicketDesk> desks,
        ITicketAccessService access,
        IPartyDirectory parties,
        ILocalClock localClock,
        IClock clock,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<TicketBoardCards> stringLocalizer,
        ITeamManager teams = null)
    {
        _statuses = statuses;
        _priorities = priorities;
        _desks = desks;
        _access = access;
        _parties = parties;
        _localClock = localClock;
        _clock = clock;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        _teams = teams;
        S = stringLocalizer;
    }

    /// <summary>
    /// Makes the cards of tickets the viewer may see.
    /// </summary>
    /// <param name="tickets">The tickets.</param>
    /// <param name="board">The board they are on.</param>
    /// <param name="viewer">Who looks at the board.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The cards, in the order of the tickets.</returns>
    public async Task<IReadOnlyList<BoardCard>> CreateAsync(IReadOnlyList<ContentItem> tickets, Board board, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        if (tickets.Count == 0)
        {
            return [];
        }

        var parts = tickets.Select(ticket => (Ticket: ticket, Part: ticket.GetOrCreate<TicketPart>() ?? new TicketPart())).ToList();
        var statuses = (await _statuses.GetAllAsync(cancellationToken)).ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        var priorities = (await _priorities.GetAllAsync(cancellationToken)).ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        var desks = (await _desks.GetAllAsync(cancellationToken)).ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        var names = await _parties.GetNamesAsync(
            parts.SelectMany(item => new[] { item.Part.Requester, string.IsNullOrEmpty(item.Part.AssigneeId) ? default : new PartyRef(PartyKinds.User, item.Part.AssigneeId) })
                .Where(party => !party.IsEmpty)
                .Distinct()
                .ToList(),
            cancellationToken) ?? new Dictionary<PartyRef, string>();
        var teamNames = _teams is not null
            ? (await _teams.ListTreeAsync(cancellationToken)).ToDictionary(item => item.Team.ItemId, item => item.Team.Name, StringComparer.Ordinal)
            : [];
        var now = _clock.UtcNow;
        var httpContext = _httpContextAccessor.HttpContext;

        // The desk is shown when the board spans desks; a board of one desk needs no reminder of it.
        var showDesk = TicketBoardSource.TicketQueryOf(board).DeskIds is not { Count: 1 };
        var cards = new List<BoardCard>();

        foreach (var (ticket, part) in parts)
        {
            var status = statuses.GetValueOrDefault(part.StatusId ?? string.Empty);
            var priority = priorities.GetValueOrDefault(part.PriorityId ?? string.Empty);
            var updatedUtc = ticket.ModifiedUtc ?? ticket.CreatedUtc ?? now;
            var assigneeName = string.IsNullOrEmpty(part.AssigneeId) ? null : names.GetValueOrDefault(new PartyRef(PartyKinds.User, part.AssigneeId), part.AssigneeId);
            var requesterName = !part.Requester.IsEmpty && names.TryGetValue(part.Requester, out var name)
                ? name
                : part.RequesterContact?.Name ?? part.RequesterContact?.Email;
            var teamName = teamNames.GetValueOrDefault(part.TeamId ?? string.Empty);

            var tags = new List<BoardCardTag>();

            if (priority is not null)
            {
                tags.Add(new BoardCardTag(priority.Name, "fa-solid fa-flag", S["Priority"], priority.Color));
            }

            if (part.NextDueUtc is { } due && due <= now)
            {
                tags.Add(new BoardCardTag(S["Past its target"], Variant: "danger"));
            }
            else if (part.NextDueUtc is { } next && next > now)
            {
                tags.Add(new BoardCardTag(S["Due {0}", await LocalAsync(next)], "fa-regular fa-clock"));
            }

            var meta = new List<BoardCardTag>();

            if (!string.IsNullOrEmpty(requesterName))
            {
                meta.Add(new BoardCardTag(requesterName, "fa-solid fa-user", S["Requester"]));
            }

            meta.Add(assigneeName is null
                ? new BoardCardTag(S["Unassigned"], "fa-solid fa-user-slash", S["Assignee"])
                : new BoardCardTag(assigneeName, "fa-solid fa-user-check", S["Assignee"]));

            if (!string.IsNullOrEmpty(teamName))
            {
                meta.Add(new BoardCardTag(teamName, "fa-solid fa-people-group", S["Team"]));
            }

            if (showDesk && desks.GetValueOrDefault(part.DeskId ?? string.Empty)?.Name is { } deskName)
            {
                meta.Add(new BoardCardTag(deskName, "fa-solid fa-inbox", S["Desk"]));
            }

            cards.Add(new BoardCard
            {
                Id = ticket.ContentItemId,
                Number = part.Number,
                Title = ticket.DisplayText,
                Url = httpContext is null
                    ? null
                    : _linkGenerator.GetPathByAction(httpContext, "Display", "Tickets", new { area = TicketsConstants.Features.Tickets, id = ticket.ContentItemId }),
                StatusId = part.StatusId,
                StatusName = status?.Name,
                StatusColor = status?.Color,
                Group = part.StatusCategory.ToString(),
                CanMove = !TicketLifecycle.IsReadOnly(part) && await _access.CanAsync(viewer, ticket, TicketOperation.Edit, cancellationToken),
                UpdatedUtc = DateTime.SpecifyKind(updatedUtc, DateTimeKind.Utc),
                UpdatedText = await LocalAsync(updatedUtc),
                Tags = tags,
                Meta = meta,
                Lane = board?.SwimlaneField switch
                {
                    TicketBoardLanes.Priority => new BoardLane(priority?.ItemId ?? string.Empty, priority?.Name ?? S["No priority"]),
                    TicketBoardLanes.Assignee => new BoardLane(part.AssigneeId ?? string.Empty, assigneeName ?? S["Unassigned"]),
                    TicketBoardLanes.Team => new BoardLane(part.TeamId ?? string.Empty, teamName ?? S["No team"]),
                    _ => null,
                },
            });
        }

        return cards;
    }

    private async Task<string> LocalAsync(DateTime utc)
        => (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).ToString("g", CultureInfo.CurrentCulture);
}
