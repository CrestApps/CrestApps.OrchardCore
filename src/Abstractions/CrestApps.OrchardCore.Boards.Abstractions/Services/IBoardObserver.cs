using CrestApps.OrchardCore.Boards.Models;

namespace CrestApps.OrchardCore.Boards.Services;

/// <summary>
/// Hears about the moves made on boards, after the board's source made them, such as to start a workflow, and about the
/// boards deleted.
/// </summary>
public interface IBoardObserver
{
    /// <summary>
    /// A card was moved to another column and its record to another status.
    /// </summary>
    /// <param name="change">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task CardMovedAsync(BoardCardMoved change, CancellationToken cancellationToken = default);

    /// <summary>
    /// A board was deleted, from the editor, a recipe or code. A module that still keeps the board in an earlier shape
    /// (an <see cref="IBoardFallbackProvider"/>) forgets it here, so the board doesn't come back from there.
    /// </summary>
    /// <param name="board">The board, as it was.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task BoardDeletedAsync(Board board, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
