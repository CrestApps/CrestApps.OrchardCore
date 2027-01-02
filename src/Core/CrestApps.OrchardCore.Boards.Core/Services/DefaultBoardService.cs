using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Teams.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Boards.Core.Services;

/// <summary>
/// The default <see cref="IBoardService"/>. A board's cards come from its source, one query per column, so only the
/// records the viewer may see show; a move is made by the source (<see cref="IBoardSource.MoveAsync"/>), never by the
/// board, so the module's life cycle and rules apply as on the record's own page.
/// </summary>
public sealed class DefaultBoardService : IBoardService
{
    private static readonly IReadOnlySet<string> _noTeams = new HashSet<string>(StringComparer.Ordinal);

    private readonly ICatalog<Board> _boards;
    private readonly IEnumerable<IBoardFallbackProvider> _fallbacks;
    private readonly IEnumerable<IBoardObserver> _observers;
    private readonly Lazy<IEnumerable<IBoardSource>> _registeredSources;
    private readonly ITeamMembershipService _memberships;
    private readonly BoardOptions _options;
    private readonly IAuthorizationService _authorizationService;
    private readonly Dictionary<string, IBoardSource> _sources = new(StringComparer.Ordinal);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultBoardService"/> class.
    /// </summary>
    public DefaultBoardService(
        ICatalog<Board> boards,
        IEnumerable<IBoardFallbackProvider> fallbacks,
        IEnumerable<IBoardObserver> observers,
        Lazy<IEnumerable<IBoardSource>> sources,
        IOptions<BoardOptions> options,
        IAuthorizationService authorizationService,
        IStringLocalizer<DefaultBoardService> stringLocalizer,
        ITeamMembershipService memberships = null)
    {
        _boards = boards;
        _fallbacks = fallbacks;
        _observers = observers;
        _registeredSources = sources;
        _memberships = memberships;
        _options = options.Value;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public IBoardSource GetSource(string kind)
    {
        if (string.IsNullOrEmpty(kind) || !_options.Sources.TryGetValue(kind, out var type))
        {
            return null;
        }

        if (!_sources.TryGetValue(kind, out var source))
        {
            source = _registeredSources.Value.FirstOrDefault(item => item.GetType() == type);

            if (source is null)
            {
                return null;
            }

            _sources[kind] = source;
        }

        return source;
    }

    /// <inheritdoc/>
    public IReadOnlyList<IBoardSource> GetSources()
        => [.. _options.Sources.Keys.Order(StringComparer.Ordinal).Select(GetSource).Where(source => source is not null)];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Board>> ListVisibleAsync(ClaimsPrincipal user, string sourceKind = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var viewable = new Dictionary<string, bool>(StringComparer.Ordinal);
        var userId = UserIdOf(user);
        var boards = await AllAsync(cancellationToken);
        var teams = boards.Any(board => !string.IsNullOrEmpty(board.SharedWithTeamId))
            ? await TeamsOfAsync(userId, cancellationToken)
            : _noTeams;
        var visible = new List<Board>();

        foreach (var board in boards)
        {
            if ((!string.IsNullOrEmpty(sourceKind) && !string.Equals(board.Source, sourceKind, StringComparison.Ordinal))
                || !BoardColumns.IsVisible(board, userId, teams))
            {
                continue;
            }

            if (!viewable.TryGetValue(board.Source ?? string.Empty, out var canView))
            {
                canView = GetSource(board.Source) is { } source && await source.CanViewAsync(user, cancellationToken);
                viewable[board.Source ?? string.Empty] = canView;
            }

            if (canView)
            {
                visible.Add(board);
            }
        }

        return [.. visible
            .OrderBy(board => board.Order)
            .ThenBy(board => board.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <inheritdoc/>
    public async Task<Board> FindVisibleAsync(ClaimsPrincipal user, string boardId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrEmpty(boardId)
            || await FindAsync(boardId, cancellationToken) is not { } board
            || GetSource(board.Source) is not { } source
            || !await source.CanViewAsync(user, cancellationToken))
        {
            return null;
        }

        var userId = UserIdOf(user);
        var teams = string.IsNullOrEmpty(board.SharedWithTeamId) ? _noTeams : await TeamsOfAsync(userId, cancellationToken);

        return BoardColumns.IsVisible(board, userId, teams) ? board : null;
    }

    /// <inheritdoc/>
    public async Task<bool> CanCreateAsync(ClaimsPrincipal user, string sourceKind, CancellationToken cancellationToken = default)
        => GetSource(sourceKind) is { } source && await _authorizationService.AuthorizeAsync(user, source.ManageOwnPermission);

    /// <inheritdoc/>
    public async Task<bool> CanShareAsync(ClaimsPrincipal user, string sourceKind, CancellationToken cancellationToken = default)
        => GetSource(sourceKind) is { } source && await _authorizationService.AuthorizeAsync(user, source.ManageSharedPermission);

    /// <inheritdoc/>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, Board board, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(board);

        if (GetSource(board.Source) is not { } source)
        {
            return false;
        }

        if (string.IsNullOrEmpty(board.OwnerId))
        {
            return await _authorizationService.AuthorizeAsync(user, source.ManageSharedPermission);
        }

        // A personal board is its owner's alone; not even a manager of shared boards rearranges it.
        return string.Equals(board.OwnerId, UserIdOf(user), StringComparison.Ordinal)
            && await _authorizationService.AuthorizeAsync(user, source.ManageOwnPermission);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BoardColumnCards>> LoadAsync(ClaimsPrincipal user, Board board, BoardFilter filter = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(board);

        var columns = new List<BoardColumnCards>();

        if (GetSource(board.Source) is not { } source)
        {
            return columns;
        }

        var statuses = await source.GetStatusesAsync(cancellationToken);

        foreach (var column in board.Columns ?? [])
        {
            var columnStatuses = statuses.Where(status => column.StatusIds?.Contains(status.Id, StringComparer.Ordinal) == true).ToList();

            // A query with no status would list every status, so a column whose statuses are all gone shows nothing.
            if (columnStatuses.Count == 0)
            {
                columns.Add(new BoardColumnCards { Column = column });

                continue;
            }

            var page = await source.GetCardsAsync(
                new BoardCardQuery
                {
                    Board = board,
                    Column = column,
                    StatusIds = [.. columnStatuses.Select(status => status.Id)],
                    Filter = filter,
                },
                user,
                cancellationToken);

            columns.Add(new BoardColumnCards
            {
                Column = column,
                Statuses = columnStatuses,
                Cards = page?.Cards ?? [],
                Total = page?.Total ?? 0,
            });
        }

        return columns;
    }

    /// <inheritdoc/>
    public async Task<BoardMoveResult> MoveAsync(ClaimsPrincipal user, Board board, BoardMove move, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(move);

        var column = board.Columns?.FirstOrDefault(item => string.Equals(item.Id, move.ColumnId, StringComparison.Ordinal));

        if (column is null || GetSource(board.Source) is not { } source)
        {
            return Refused(S["That column isn't on the board any more. Load the board again."], stale: true);
        }

        // A record the user may not see is answered as one that doesn't exist.
        if (string.IsNullOrEmpty(move.CardId)
            || await source.GetCardStateAsync(move.CardId, user, cancellationToken) is not { } state)
        {
            return Refused(S["The card wasn't found."], stale: true);
        }

        if (!state.CanEdit)
        {
            return Refused(S["You may not change {0}.", state.Name]);
        }

        if (!string.IsNullOrEmpty(move.ShownStatusId) && !string.Equals(move.ShownStatusId, state.StatusId, StringComparison.Ordinal))
        {
            return Refused(S["Someone else changed {0} while you had the board open. The board shows it as it is now.", state.Name], stale: true);
        }

        var statuses = await source.GetStatusesAsync(cancellationToken);
        var target = BoardColumns.Target(column, [.. statuses.Select(status => status.Id)], state.StatusId, move.StatusId);

        switch (target.Kind)
        {
            case BoardTargetKind.Unchanged:
                return new BoardMoveResult();

            case BoardTargetKind.Choose:
                return new BoardMoveResult
                {
                    Choices = [.. statuses.Where(status => target.Choices.Contains(status.Id, StringComparer.Ordinal))],
                };

            case BoardTargetKind.NotInColumn:
                return Refused(S["That status isn't in the column {0}.", column.Name]);

            case BoardTargetKind.NoStatus:
                return Refused(S["The column {0} has no status, so no card can move to it.", column.Name]);
        }

        // The board never writes a status: the source moves the record through its own service and rules.
        var result = await source.MoveAsync(
            new BoardSourceMove
            {
                Board = board,
                Column = column,
                CardId = state.Id ?? move.CardId,
                StatusId = target.StatusId,
            },
            user,
            cancellationToken);

        if (result is null || !result.Succeeded)
        {
            return new BoardMoveResult { Card = result?.Card, Errors = result?.Errors ?? [S["The card couldn't be moved."].Value] };
        }

        var warnings = new List<string>();

        // A work-in-progress limit warns and never refuses: the column is counted as the user sees it now.
        if (column.Limit is int limit && limit > 0)
        {
            var page = await source.GetCardsAsync(
                new BoardCardQuery
                {
                    Board = board,
                    Column = column,
                    StatusIds = [.. statuses.Where(status => column.StatusIds.Contains(status.Id, StringComparer.Ordinal)).Select(status => status.Id)],
                    Take = 1,
                },
                user,
                cancellationToken);

            if (page?.Total > limit)
            {
                warnings.Add(S["The column {0} now holds {1} cards, more than its limit of {2}.", column.Name, page.Total, limit]);
            }
        }

        var moved = new BoardCardMoved
        {
            Board = board,
            Column = column,
            Card = result.Card,
            CardId = state.Id ?? move.CardId,
            PreviousStatusId = state.StatusId,
            StatusId = target.StatusId,
            User = user,
        };

        foreach (var observer in _observers)
        {
            await observer.CardMovedAsync(moved, cancellationToken);
        }

        return new BoardMoveResult { Card = result.Card, Changed = true, Warnings = warnings };
    }

    private async Task<IReadOnlyList<Board>> AllAsync(CancellationToken cancellationToken)
    {
        var boards = (await _boards.GetAllAsync(cancellationToken)).ToList();

        // Boards a module still keeps in an earlier shape show until they are moved; a stored board with the same id wins.
        foreach (var fallback in _fallbacks)
        {
            var ids = boards.Select(board => board.ItemId).ToHashSet(StringComparer.Ordinal);

            boards.AddRange((await fallback.GetBoardsAsync(cancellationToken)).Where(board => board is not null && !ids.Contains(board.ItemId)));
        }

        return boards;
    }

    private async Task<Board> FindAsync(string boardId, CancellationToken cancellationToken)
    {
        if (await _boards.FindByIdAsync(boardId, cancellationToken) is { } board)
        {
            return board;
        }

        foreach (var fallback in _fallbacks)
        {
            if ((await fallback.GetBoardsAsync(cancellationToken)).FirstOrDefault(item => string.Equals(item?.ItemId, boardId, StringComparison.Ordinal)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private async Task<IReadOnlySet<string>> TeamsOfAsync(string userId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(userId) || _memberships is null
            ? _noTeams
            : (await _memberships.GetMembershipsAsync(userId, cancellationToken: cancellationToken)).Select(member => member.TeamId).ToHashSet(StringComparer.Ordinal);

    private static string UserIdOf(ClaimsPrincipal user)
        => user.FindFirstValue(ClaimTypes.NameIdentifier);

    private static BoardMoveResult Refused(string error, bool stale = false)
        => new() { Errors = [error], Stale = stale };
}
