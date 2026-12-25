using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Tickets.Boards;

/// <summary>
/// Moves the ticket boards the service desk kept in its own records to boards of the Boards building block, with the
/// same ids, so links and pins keep working. Each pass copies the boards not moved yet, then checks every earlier board
/// against its copy and writes the report to the log; the step is done only when every board checks out. Until then
/// <see cref="TicketBoardsFallbackProvider"/> shows the earlier boards that have no copy yet. A board already moved is
/// never written again, so running the step twice changes nothing.
/// </summary>
public sealed class TicketBoardsToBoardsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Tickets.BoardsToBoards";

    private readonly ICatalog<TicketBoard> _ticketBoards;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardsToBoardsStep"/> class.
    /// </summary>
    /// <param name="ticketBoards">The earlier ticket boards.</param>
    /// <param name="services">The services, for the boards (resolved when the step runs, as Boards may be enabled later).</param>
    /// <param name="logger">The logger.</param>
    public TicketBoardsToBoardsStep(ICatalog<TicketBoard> ticketBoards, IServiceProvider services, ILogger<TicketBoardsToBoardsStep> logger)
    {
        _ticketBoards = ticketBoards;
        _services = services;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The Boards feature is enabled by a migration of its own; until it is, the step waits for the next pass.
        if (_services.GetService<ICatalog<Board>>() is not { } boards)
        {
            _logger.LogWarning("Ticket boards can't move to Boards yet: the Boards feature isn't enabled. The step runs again on the next pass.");

            return false;
        }

        var earlier = await _ticketBoards.GetAllAsync(cancellationToken);
        var copied = 0;

        foreach (var ticketBoard in earlier)
        {
            if (await boards.FindByIdAsync(ticketBoard.ItemId, cancellationToken) is null)
            {
                await boards.CreateAsync(TicketBoardMapping.ToBoard(ticketBoard), cancellationToken);
                copied++;
            }
        }

        // The verification: every earlier board has a board of tickets with its id, and one nobody changed since has its
        // columns.
        var missing = new List<string>();
        var different = new List<string>();

        foreach (var ticketBoard in earlier)
        {
            if (await boards.FindByIdAsync(ticketBoard.ItemId, cancellationToken) is not { } board
                || !string.Equals(board.Source, TicketBoardSource.SourceKind, StringComparison.Ordinal))
            {
                missing.Add(ticketBoard.ItemId);
            }
            else if (board.ModifiedUtc is null && !TicketBoardMapping.SameColumns(ticketBoard, board))
            {
                different.Add(ticketBoard.ItemId);
            }
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Ticket boards moved to Boards: {Total} earlier boards, {Copied} copied on this pass, {Missing} missing, {Different} with different columns.",
                earlier.Count,
                copied,
                missing.Count,
                different.Count);
        }

        if (missing.Count > 0 || different.Count > 0)
        {
            _logger.LogWarning(
                "Ticket boards not verified yet; the earlier boards keep showing until they are. Missing: {Missing}. Different columns: {Different}.",
                string.Join(", ", missing),
                string.Join(", ", different));

            return false;
        }

        return true;
    }
}

/// <summary>
/// Shows the earlier ticket boards that have not been moved to Boards yet, while <see cref="TicketBoardsToBoardsStep"/>
/// is pending, so nobody loses a board during the move. A board moved is read from Boards, which wins by id.
/// </summary>
public sealed class TicketBoardsFallbackProvider : IBoardFallbackProvider
{
    private readonly ICatalog<TicketBoard> _ticketBoards;
    private readonly ResumableSteps _steps;
    private IReadOnlyList<Board> _boards;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardsFallbackProvider"/> class.
    /// </summary>
    /// <param name="ticketBoards">The earlier ticket boards.</param>
    /// <param name="steps">The resumable steps.</param>
    public TicketBoardsFallbackProvider(ICatalog<TicketBoard> ticketBoards, ResumableSteps steps)
    {
        _ticketBoards = ticketBoards;
        _steps = steps;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Board>> GetBoardsAsync(CancellationToken cancellationToken = default)
        => _boards ??= await _steps.IsPendingAsync(TicketBoardsToBoardsStep.StepName)
            ? [.. (await _ticketBoards.GetAllAsync(cancellationToken)).Select(TicketBoardMapping.ToBoard)]
            : [];
}

/// <summary>
/// Forgets the earlier ticket board of a board that is deleted, so neither <see cref="TicketBoardsToBoardsStep"/> nor
/// <see cref="TicketBoardsFallbackProvider"/> brings it back while the move is still pending.
/// </summary>
public sealed class TicketBoardDeletionObserver : IBoardObserver
{
    private readonly ICatalog<TicketBoard> _ticketBoards;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketBoardDeletionObserver"/> class.
    /// </summary>
    /// <param name="ticketBoards">The earlier ticket boards.</param>
    public TicketBoardDeletionObserver(ICatalog<TicketBoard> ticketBoards)
    {
        _ticketBoards = ticketBoards;
    }

    /// <inheritdoc/>
    public Task CardMovedAsync(BoardCardMoved change, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task BoardDeletedAsync(Board board, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(board);

        if (await _ticketBoards.FindByIdAsync(board.ItemId, cancellationToken) is { } earlier)
        {
            await _ticketBoards.DeleteAsync(earlier, cancellationToken);
        }
    }
}

/// <summary>
/// Turns an earlier ticket board into a board of tickets.
/// </summary>
public static class TicketBoardMapping
{
    /// <summary>
    /// Returns the board of tickets an earlier ticket board becomes: the same id, name, sharing, order and columns, its
    /// query as the board's filter.
    /// </summary>
    /// <param name="ticketBoard">The earlier board.</param>
    /// <returns>The board.</returns>
    public static Board ToBoard(TicketBoard ticketBoard)
    {
        ArgumentNullException.ThrowIfNull(ticketBoard);

        return new Board
        {
            ItemId = ticketBoard.ItemId,
            Name = ticketBoard.Name,
            Description = ticketBoard.Description,
            Source = TicketBoardSource.SourceKind,
            Filter = TicketBoardSource.FilterOf(ticketBoard.Query),
            OwnerId = ticketBoard.OwnerId,
            SharedWithTeamId = ticketBoard.SharedWithTeamId,
            Order = ticketBoard.Order,
            CreatedUtc = ticketBoard.CreatedUtc,
            Columns = [.. (ticketBoard.Columns ?? []).Select(column => new BoardColumn
            {
                Id = column.Id,
                Name = column.Name,
                StatusIds = [.. column.StatusIds ?? []],
                DefaultStatusId = column.DefaultStatusId,
                Limit = column.Limit,
            })],
        };
    }

    /// <summary>
    /// Returns whether a board has the columns of an earlier ticket board: the same ids, names and statuses, in order.
    /// </summary>
    /// <param name="ticketBoard">The earlier board.</param>
    /// <param name="board">The board.</param>
    /// <returns>Whether they match.</returns>
    public static bool SameColumns(TicketBoard ticketBoard, Board board)
    {
        ArgumentNullException.ThrowIfNull(ticketBoard);
        ArgumentNullException.ThrowIfNull(board);

        var earlier = ticketBoard.Columns ?? [];
        var now = board.Columns ?? [];

        return earlier.Count == now.Count
            && earlier.Zip(now).All(pair => string.Equals(pair.First.Id, pair.Second.Id, StringComparison.Ordinal)
                && string.Equals(pair.First.Name, pair.Second.Name, StringComparison.Ordinal)
                && (pair.First.StatusIds ?? []).SequenceEqual(pair.Second.StatusIds ?? [], StringComparer.Ordinal));
    }
}
