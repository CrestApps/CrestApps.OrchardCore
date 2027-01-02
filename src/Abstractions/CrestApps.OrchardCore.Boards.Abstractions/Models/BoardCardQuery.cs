namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// The cards a board source is asked for: those of one column of a board, as one viewer may see them.
/// </summary>
public sealed class BoardCardQuery
{
    /// <summary>
    /// Gets the board, with its filter and swimlane field.
    /// </summary>
    public Board Board { get; init; }

    /// <summary>
    /// Gets the column.
    /// </summary>
    public BoardColumn Column { get; init; }

    /// <summary>
    /// Gets the column's statuses that still exist, in the source's order; never empty.
    /// </summary>
    public IReadOnlyList<string> StatusIds { get; init; } = [];

    /// <summary>
    /// Gets what the viewer narrows the board to, if anything.
    /// </summary>
    public BoardFilter Filter { get; init; }

    /// <summary>
    /// Gets how many cards to return at most; the total still counts them all.
    /// </summary>
    public int Take { get; init; } = BoardsConstants.CardsPerColumn;
}
