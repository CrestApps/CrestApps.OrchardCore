using System.Security.Claims;
using CrestApps.OrchardCore.Boards.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Boards.Services;

/// <summary>
/// The records a kind of board shows, registered by the module that owns them with
/// <c>AddBoardSource&lt;T&gt;(kind)</c>: their status values (which columns are made of), the cards of a column as a
/// viewer may see them, and the move of one record to another status. Boards never read the module's records or write
/// a status themselves: every card goes through <see cref="GetCardsAsync"/>, which applies the module's own access
/// rules, and every move through <see cref="MoveAsync"/>, which uses the module's own transition service.
/// </summary>
public interface IBoardSource
{
    /// <summary>
    /// Gets the source's kind, kept on each board (<see cref="Board.Source"/>), such as <c>Ticket</c>.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets the name of the records the source shows, such as <em>Tickets</em>.
    /// </summary>
    LocalizedString DisplayName { get; }

    /// <summary>
    /// Gets the title of the list of the source's boards, such as <em>Ticket Boards</em>.
    /// </summary>
    LocalizedString BoardsTitle { get; }

    /// <summary>
    /// Gets the name of the admin menu the source shows pinned boards under, such as <em>Service Desk</em>; empty when
    /// the source's boards can't be pinned.
    /// </summary>
    LocalizedString MenuName => null;

    /// <summary>
    /// Gets whether the source's records have an assignee, so the board offers to narrow its cards to the viewer's own
    /// or to the unassigned ones (<see cref="BoardFilter.Assignee"/>).
    /// </summary>
    bool FiltersByAssignee => false;

    /// <summary>
    /// Gets the permission to create and arrange boards of this source shared with everybody or a team.
    /// </summary>
    Permission ManageSharedPermission => BoardsPermissions.ManageBoards;

    /// <summary>
    /// Gets the permission to create and arrange one's own boards of this source.
    /// </summary>
    Permission ManageOwnPermission => BoardsPermissions.ManageOwnBoards;

    /// <summary>
    /// Returns whether a user may see any of the source's records, and so open its boards.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the status values columns are made of, in the source's order.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The statuses.</returns>
    Task<IReadOnlyList<BoardStatus>> GetStatusesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the columns a new board of the source starts with, from left to right.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The columns.</returns>
    Task<IReadOnlyList<BoardColumn>> GetColumnsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the fields the source can group cards by in swimlanes.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The fields; none when the source has no swimlanes.</returns>
    Task<IReadOnlyList<BoardSwimlaneField>> GetSwimlaneFieldsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<BoardSwimlaneField>>([]);

    /// <summary>
    /// Gets, for each status group, the groups a record can move to, so a drag greys out the columns it can't reach.
    /// The source still decides each move.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The groups each group reaches, or <see langword="null"/> when any move may be tried.</returns>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTransitionsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(null);

    /// <summary>
    /// Gets the address of a SignalR hub that tells open boards when the source's records change: the board invokes
    /// <c>Subscribe</c> on it and reloads on each <c>CardsChanged</c>.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The hub's address, or <see langword="null"/> to have the board poll.</returns>
    Task<string> GetLiveUpdatesUrlAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<string>(null);

    /// <summary>
    /// Lists the cards of one column, as a viewer may see them: only the records the viewer may see in the module,
    /// narrowed by the board's filter and the viewer's, in the given statuses.
    /// </summary>
    /// <param name="query">The board, the column, its statuses and the viewer's filter.</param>
    /// <param name="viewer">The viewer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The cards and their total.</returns>
    Task<BoardCardPage> GetCardsAsync(BoardCardQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds where a record stands for a viewer, before it is moved.
    /// </summary>
    /// <param name="cardId">The record.</param>
    /// <param name="viewer">The viewer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The card's state, or <see langword="null"/> when there is no such record or the viewer may not see it.</returns>
    Task<BoardCardState> GetCardStateAsync(string cardId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a record to a status through the module's own transition service, which keeps its life cycle and rules.
    /// </summary>
    /// <param name="move">The board, the column, the record and the status.</param>
    /// <param name="viewer">The user moving the card.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The card as it is now, or why the move was refused.</returns>
    Task<BoardSourceMoveResult> MoveAsync(BoardSourceMove move, ClaimsPrincipal viewer, CancellationToken cancellationToken = default);
}
