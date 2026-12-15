using CrestApps.OrchardCore.Boards.Models;

namespace CrestApps.OrchardCore.Boards.Services;

/// <summary>
/// The boards a module still keeps in an earlier shape of its own while a step moves them to boards (expand and
/// contract): until the move is verified, the board service reads them beside the stored boards, so nobody loses a
/// board while it is moved. A stored board with the same id wins. A board deleted meanwhile is told to the
/// <see cref="IBoardObserver"/>s, so a module forgets its earlier shape there and the board stays deleted.
/// </summary>
public interface IBoardFallbackProvider
{
    /// <summary>
    /// Gets the boards not yet moved, as boards; none once the move is verified.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The boards.</returns>
    Task<IReadOnlyList<Board>> GetBoardsAsync(CancellationToken cancellationToken = default);
}
