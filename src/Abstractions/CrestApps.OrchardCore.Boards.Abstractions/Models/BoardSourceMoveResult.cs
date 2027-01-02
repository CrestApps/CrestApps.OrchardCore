namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// What a board source did with a move.
/// </summary>
public sealed class BoardSourceMoveResult
{
    /// <summary>
    /// Gets the card as it is now, or <see langword="null"/> when the viewer may no longer see it.
    /// </summary>
    public BoardCard Card { get; init; }

    /// <summary>
    /// Gets why the source refused the move.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets whether the record moved.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
