using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Boards;

/// <summary>
/// Tickets on boards. A board of tickets keeps its <see cref="TicketQuery"/> (desks, teams, ticket types, assignee and
/// order) as the board's filter; its cards are listed through the viewer's desk scope, one query per column; a move sets
/// the status through <see cref="ITicketService.UpdateAsync"/>, so the life cycle, approval holds and every rule of a
/// status change apply as they do on the ticket page.
/// </summary>
public sealed class TicketBoardSource : IBoardSource
{
    /// <summary>
    /// The kind of the ticket board source.
    /// </summary>
    public const string SourceKind = TicketsConstants.RecordKind;

    /// <summary>
    /// The property of the user record the boards a user pinned were kept in before the ticket boards moved to Boards.
    /// </summary>
    public const string EarlierPinsProperty = "TicketBoardPinsPart";

    private readonly ICatalog<TicketStatus> _statuses;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly IPartyDirectory _parties;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly LinkGenerator _linkGenerator;
    private readonly IServiceProvider _services;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardSource"/> class.
    /// </summary>
    public TicketBoardSource(
        ICatalog<TicketStatus> statuses,
        ICatalog<TicketPriority> priorities,
        ICatalog<TicketDesk> desks,
        ITicketService tickets,
        ITicketAccessService access,
        IPartyDirectory parties,
        ILocalClock localClock,
        IClock clock,
        LinkGenerator linkGenerator,
        IServiceProvider services,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<TicketBoardSource> stringLocalizer)
    {
        _statuses = statuses;
        _priorities = priorities;
        _desks = desks;
        _tickets = tickets;
        _access = access;
        _parties = parties;
        _localClock = localClock;
        _clock = clock;
        _linkGenerator = linkGenerator;
        _services = services;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Kind => SourceKind;

    /// <inheritdoc/>
    public LocalizedString DisplayName => S["Tickets"];

    /// <inheritdoc/>
    public LocalizedString BoardsTitle => S["Ticket boards"];

    /// <inheritdoc/>
    public LocalizedString MenuName => S["Service desk"];

    /// <inheritdoc/>
    public bool FiltersByAssignee => true;

    /// <inheritdoc/>
    public Permission ManageSharedPermission => TicketsPermissions.ManageTicketBoards;

    /// <inheritdoc/>
    public Permission ManageOwnPermission => TicketsPermissions.ManageOwnTicketBoards;

    /// <inheritdoc/>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => user is not null && (await _access.GetViewScopesAsync(user, cancellationToken)).Count > 0;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BoardStatus>> GetStatusesAsync(CancellationToken cancellationToken = default)
        => [.. (await OrderedStatusesAsync(cancellationToken)).Select(StatusOf)];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BoardColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => [.. TicketBoardDefaults.Columns(await OrderedStatusesAsync(cancellationToken), CategoryName).Select(column => new BoardColumn
        {
            Id = column.Id,
            Name = column.Name,
            StatusIds = [.. column.StatusIds],
        })];

    /// <inheritdoc/>
    public Task<IReadOnlyList<BoardSwimlaneField>> GetSwimlaneFieldsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<BoardSwimlaneField>>(
        [
            new(Lanes.Priority, S["Priority"]),
            new(Lanes.Assignee, S["Assignee"]),
            new(Lanes.Team, S["Team"]),
        ]);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTransitionsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(Enum.GetValues<TicketStatusCategory>().ToDictionary(
            category => category.ToString(),
            category => (IReadOnlyList<string>)[.. TicketLifecycle.Transitions.Next(category).Select(next => next.ToString()).Append(category.ToString())]));

    /// <inheritdoc/>
    public Task<string> GetLiveUpdatesUrlAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(_httpContextAccessor.HttpContext is { } httpContext && _services.GetService<RealTime.TicketBoardNotifier>() is not null
            ? SignalRHubRoutes.GetTenantAwareHubUrl<RealTime.TicketBoardHub>(httpContext)
            : null);

    /// <inheritdoc/>
    public async Task<BoardCardPage> GetCardsAsync(BoardCardQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(viewer);

        var scoped = await _access.ApplyScopeAsync(viewer, QueryOf(query), cancellationToken);

        if (scoped is null)
        {
            return new BoardCardPage();
        }

        var (tickets, total) = await _tickets.ListAsync(scoped, cancellationToken);

        return new BoardCardPage
        {
            Cards = await CardsAsync(tickets, query.Board, viewer, cancellationToken),
            Total = total,
        };
    }

    /// <inheritdoc/>
    public async Task<BoardCardState> GetCardStateAsync(string cardId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(viewer);

        // A ticket the viewer may not see is answered as one that doesn't exist.
        if (string.IsNullOrEmpty(cardId)
            || await _tickets.GetAsync(cardId) is not { } ticket
            || !await _access.CanAsync(viewer, ticket, TicketOperation.ViewAssigned, cancellationToken))
        {
            return null;
        }

        var part = ticket.GetOrCreate<TicketPart>();

        return new BoardCardState
        {
            Id = ticket.ContentItemId,
            Name = S["ticket {0}", part.Number],
            StatusId = part.StatusId,
            CanEdit = await _access.CanAsync(viewer, ticket, TicketOperation.Edit, cancellationToken),
        };
    }

    /// <inheritdoc/>
    public async Task<BoardSourceMoveResult> MoveAsync(BoardSourceMove move, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(move);
        ArgumentNullException.ThrowIfNull(viewer);

        var result = await _tickets.UpdateAsync(
            move.CardId,
            new TicketUpdate
            {
                StatusId = move.StatusId,
                Reason = S["Moved on the board {0}.", move.Board?.Name ?? string.Empty],
            },
            TicketActor.User(viewer.FindFirstValue(ClaimTypes.NameIdentifier), viewer.Identity?.Name),
            cancellationToken);

        var card = result.Ticket is { } ticket && await _access.CanAsync(viewer, ticket, TicketOperation.ViewAssigned, cancellationToken)
            ? (await CardsAsync([ticket], move.Board, viewer, cancellationToken)) is [var first, ..] ? first : null
            : null;

        return new BoardSourceMoveResult
        {
            Card = card,
            Errors = result.Succeeded ? [] : [.. result.Errors],
        };
    }

    /// <summary>
    /// Reads a ticket board's query from its filter.
    /// </summary>
    /// <param name="board">The board.</param>
    /// <returns>The query; an empty one when the board has none.</returns>
    public static TicketQuery TicketQueryOf(Board board)
        => board?.Filter is { Count: > 0 } filter
            ? filter.Deserialize<TicketQuery>(JOptions.Default) ?? new TicketQuery()
            : new TicketQuery();

    /// <summary>
    /// Writes a ticket board's query as its filter.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>The filter.</returns>
    public static JsonObject FilterOf(TicketQuery query)
        => JsonSerializer.SerializeToNode(query ?? new TicketQuery(), JOptions.Default) as JsonObject ?? [];

    /// <summary>
    /// Returns the query of one column: the board's desks, teams, ticket types, priorities and assignee (narrowed by
    /// what the viewer searches for), the column's statuses, and at most as many tickets as the board shows.
    /// </summary>
    /// <param name="query">The column's query.</param>
    /// <returns>The query, before the viewer's scope is applied.</returns>
    public static TicketQuery QueryOf(BoardCardQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var start = TicketQueryOf(query.Board);
        var filter = query.Filter;

        return new TicketQuery
        {
            Search = string.IsNullOrWhiteSpace(filter?.Search) ? start.Search : filter.Search.Trim(),
            DeskIds = [.. start.DeskIds ?? []],
            Categories = [],
            StatusIds = [.. query.StatusIds ?? []],
            PriorityIds = [.. start.PriorityIds ?? []],
            TeamIds = [.. start.TeamIds ?? []],
            Assignee = string.IsNullOrWhiteSpace(filter?.Assignee) ? start.Assignee : filter.Assignee,
            ContentTypes = [.. start.ContentTypes ?? []],
            Requester = start.Requester,
            AccountId = start.AccountId,
            DueWithin = start.DueWithin,
            Sort = start.Sort,
            Skip = 0,
            Take = query.Take > 0 ? query.Take : BoardsConstants.CardsPerColumn,
        };
    }

    private async Task<IReadOnlyList<BoardCard>> CardsAsync(IReadOnlyList<ContentItem> tickets, Board board, ClaimsPrincipal viewer, CancellationToken cancellationToken)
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
        var teamNames = _services.GetService<ITeamManager>() is { } teams
            ? (await teams.ListTreeAsync(cancellationToken)).ToDictionary(item => item.Team.ItemId, item => item.Team.Name, StringComparer.Ordinal)
            : [];
        var now = _clock.UtcNow;
        var httpContext = _httpContextAccessor.HttpContext;

        // The desk is shown when the board spans desks; a board of one desk needs no reminder of it.
        var showDesk = TicketQueryOf(board).DeskIds is not { Count: 1 };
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
                    Lanes.Priority => new BoardLane(priority?.ItemId ?? string.Empty, priority?.Name ?? S["No priority"]),
                    Lanes.Assignee => new BoardLane(part.AssigneeId ?? string.Empty, assigneeName ?? S["Unassigned"]),
                    Lanes.Team => new BoardLane(part.TeamId ?? string.Empty, teamName ?? S["No team"]),
                    _ => null,
                },
            });
        }

        return cards;
    }

    private async Task<string> LocalAsync(DateTime utc)
        => (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).ToString("g", CultureInfo.CurrentCulture);

    private async Task<List<TicketStatus>> OrderedStatusesAsync(CancellationToken cancellationToken)
        => [.. (await _statuses.GetAllAsync(cancellationToken)).OrderBy(status => status.Order).ThenBy(status => status.Name, StringComparer.CurrentCultureIgnoreCase)];

    private static BoardStatus StatusOf(TicketStatus status)
        => new()
        {
            Id = status.ItemId,
            Name = status.Name,
            Color = status.Color,
            Group = status.Category.ToString(),
            IsFinal = status.Category == TicketStatusCategory.Closed,
        };

    private string CategoryName(TicketStatusCategory category)
        => category switch
        {
            TicketStatusCategory.New => S["New"],
            TicketStatusCategory.Open => S["Open"],
            TicketStatusCategory.Pending => S["Pending"],
            TicketStatusCategory.OnHold => S["On hold"],
            TicketStatusCategory.Solved => S["Solved"],
            _ => S["Closed"],
        };

    /// <summary>
    /// The fields a ticket board's cards can be grouped in swimlanes by.
    /// </summary>
    public static class Lanes
    {
        /// <summary>
        /// The ticket's priority.
        /// </summary>
        public const string Priority = "Priority";

        /// <summary>
        /// Who the ticket is assigned to.
        /// </summary>
        public const string Assignee = "Assignee";

        /// <summary>
        /// The ticket's team.
        /// </summary>
        public const string Team = "Team";
    }
}
