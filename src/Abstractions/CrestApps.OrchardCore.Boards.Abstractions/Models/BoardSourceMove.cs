namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A move a board asks its source to make: one record to one status of a column.
/// </summary>
public sealed class BoardSourceMove
{
    /// <summary>
    /// Gets the board, whose name the source may give as the reason.
    /// </summary>
    public Board Board { get; init; }

    /// <summary>
    /// Gets the column the card was dropped on.
    /// </summary>
    public BoardColumn Column { get; init; }

    /// <summary>
    /// Gets the record.
    /// </summary>
    public string CardId { get; init; }

    /// <summary>
    /// Gets the status the record moves to: one of the column's.
    /// </summary>
    public string StatusId { get; init; }
}
