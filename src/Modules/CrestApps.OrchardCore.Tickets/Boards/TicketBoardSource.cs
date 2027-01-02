using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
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
    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly RealTime.TicketBoardNotifier _notifier;
    private readonly TicketBoardCards _cards;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardSource"/> class.
    /// </summary>
    public TicketBoardSource(
        ICatalog<TicketStatus> statuses,
        ITicketService tickets,
        ITicketAccessService access,
        TicketBoardCards cards,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<TicketBoardSource> stringLocalizer,
        RealTime.TicketBoardNotifier notifier = null)
    {
        _statuses = statuses;
        _tickets = tickets;
        _access = access;
        _notifier = notifier;
        _cards = cards;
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
            new(TicketBoardLanes.Priority, S["Priority"]),
            new(TicketBoardLanes.Assignee, S["Assignee"]),
            new(TicketBoardLanes.Team, S["Team"]),
        ]);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTransitionsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(Enum.GetValues<TicketStatusCategory>().ToDictionary(
            category => category.ToString(),
            category => (IReadOnlyList<string>)[.. TicketLifecycle.Transitions.Next(category).Select(next => next.ToString()).Append(category.ToString())]));

    /// <inheritdoc/>
    public Task<string> GetLiveUpdatesUrlAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(_httpContextAccessor.HttpContext is { } httpContext && _notifier is not null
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
            Cards = await _cards.CreateAsync(tickets, query.Board, viewer, cancellationToken),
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
            ? (await _cards.CreateAsync([ticket], move.Board, viewer, cancellationToken)) is [var first, ..] ? first : null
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
}
