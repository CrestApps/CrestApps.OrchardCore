using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Boards;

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
