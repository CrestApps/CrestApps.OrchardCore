namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// The cards of a column.
/// </summary>
public sealed class BoardCardPage
{
    /// <summary>
    /// Gets the cards, in the board's order, at most <see cref="BoardCardQuery.Take"/>.
    /// </summary>
    public IReadOnlyList<BoardCard> Cards { get; init; } = [];

    /// <summary>
    /// Gets how many cards the column holds for the viewer, shown or not.
    /// </summary>
    public int Total { get; init; }
}
