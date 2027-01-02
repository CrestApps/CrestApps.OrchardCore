using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Boards;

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
