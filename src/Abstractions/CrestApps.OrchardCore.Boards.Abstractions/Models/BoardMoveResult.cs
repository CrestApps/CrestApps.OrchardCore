namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// What a move on a board did: the card moved, stayed, needs a status chosen, or was refused and why.
/// </summary>
public sealed class BoardMoveResult
{
    /// <summary>
    /// Gets the card as it is now, when the viewer may still see it.
    /// </summary>
    public BoardCard Card { get; init; }

    /// <summary>
    /// Gets whether the record's status changed.
    /// </summary>
    public bool Changed { get; init; }

    /// <summary>
    /// Gets the statuses to choose from, when the column has several and no default.
    /// </summary>
    public IReadOnlyList<BoardStatus> Choices { get; init; } = [];

    /// <summary>
    /// Gets whether the record changed since the board was loaded, so the board should load again.
    /// </summary>
    public bool Stale { get; init; }

    /// <summary>
    /// Gets why the move was refused.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets what the viewer should know about a move that was made, such as a column now past its work-in-progress
    /// limit. A warning never refuses a move.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    /// Gets whether the move was made, or left the card as it was without an error.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && Choices.Count == 0;

    /// <summary>
    /// Gets whether a status has to be chosen first.
    /// </summary>
    public bool NeedsChoice => Choices.Count > 0;
}
