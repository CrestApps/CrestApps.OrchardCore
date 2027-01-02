namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A column of a board with its cards, as a viewer sees it.
/// </summary>
public sealed class BoardColumnCards
{
    /// <summary>
    /// Gets the column.
    /// </summary>
    public BoardColumn Column { get; init; }

    /// <summary>
    /// Gets the column's statuses that still exist, in the source's order.
    /// </summary>
    public IReadOnlyList<BoardStatus> Statuses { get; init; } = [];

    /// <summary>
    /// Gets the cards shown, at most <see cref="BoardsConstants.CardsPerColumn"/>.
    /// </summary>
    public IReadOnlyList<BoardCard> Cards { get; init; } = [];

    /// <summary>
    /// Gets how many cards the column holds for the viewer, shown or not.
    /// </summary>
    public int Total { get; init; }

    /// <summary>
    /// Gets whether the column holds more cards than its work-in-progress limit.
    /// </summary>
    public bool OverLimit => Column?.Limit is int limit && limit > 0 && Total > limit;
}
