using System.Security.Claims;
using CrestApps.OrchardCore.Boards.Models;

namespace CrestApps.OrchardCore.Boards.Services;

/// <summary>
/// Boards as a user sees and works them: the boards they may open and arrange, the cards of each column (only those
/// the board's source lets them see), and moving a card, which the source makes.
/// </summary>
public interface IBoardService
{
    /// <summary>
    /// Finds the source of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The source, or <see langword="null"/> when none is registered for the kind.</returns>
    IBoardSource GetSource(string kind);

    /// <summary>
    /// Lists the registered sources.
    /// </summary>
    /// <returns>The sources.</returns>
    IReadOnlyList<IBoardSource> GetSources();

    /// <summary>
    /// Lists the boards the user may open: shared with everybody, shared with one of their teams, or their own, of a
    /// source whose records they may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="sourceKind">The source to list the boards of; empty for every source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The boards, in their order and then by name.</returns>
    Task<IReadOnlyList<Board>> ListVisibleAsync(ClaimsPrincipal user, string sourceKind = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a board the user may open.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="boardId">The board.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The board, or <see langword="null"/> when there is none or the user may not open it.</returns>
    Task<Board> FindVisibleAsync(ClaimsPrincipal user, string boardId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the user may create boards of a source: their own, or shared ones.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="sourceKind">The source.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanCreateAsync(ClaimsPrincipal user, string sourceKind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the user may share boards of a source with everybody or a team.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="sourceKind">The source.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanShareAsync(ClaimsPrincipal user, string sourceKind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the user may arrange or delete a board: a shared board needs the source's shared permission,
    /// their own board its own-boards permission, and nobody arranges another user's personal board.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="board">The board.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanManageAsync(ClaimsPrincipal user, Board board, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the cards of each column, as the user may see them, one source query per column.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="board">The board.</param>
    /// <param name="filter">What the user narrows the board to, if anything.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The columns, from left to right.</returns>
    Task<IReadOnlyList<BoardColumnCards>> LoadAsync(ClaimsPrincipal user, Board board, BoardFilter filter = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a card to a column: picks the status chosen, the column's default or its only status, and asks the
    /// board's source to move the record (<see cref="IBoardSource.MoveAsync"/>); the board never writes a status. A
    /// column past its work-in-progress limit after the move gives a warning, never a refusal.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="board">The board.</param>
    /// <param name="move">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the move did.</returns>
    Task<BoardMoveResult> MoveAsync(ClaimsPrincipal user, Board board, BoardMove move, CancellationToken cancellationToken = default);
}
