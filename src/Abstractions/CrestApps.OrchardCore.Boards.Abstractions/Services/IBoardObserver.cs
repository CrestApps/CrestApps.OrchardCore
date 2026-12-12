using System.Security.Claims;
using CrestApps.OrchardCore.Boards.Models;

namespace CrestApps.OrchardCore.Boards.Services;

/// <summary>
/// Hears about the moves made on boards, after the board's source made them, such as to start a workflow.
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
}

/// <summary>
/// A card a user moved on a board.
/// </summary>
public sealed class BoardCardMoved
{
    /// <summary>
    /// Gets the board.
    /// </summary>
    public Board Board { get; init; }

    /// <summary>
    /// Gets the column the card was dropped on.
    /// </summary>
    public BoardColumn Column { get; init; }

    /// <summary>
    /// Gets the card as it is now, if the user may still see it.
    /// </summary>
    public BoardCard Card { get; init; }

    /// <summary>
    /// Gets the record's id.
    /// </summary>
    public string CardId { get; init; }

    /// <summary>
    /// Gets the status the record was in.
    /// </summary>
    public string PreviousStatusId { get; init; }

    /// <summary>
    /// Gets the status the record moved to.
    /// </summary>
    public string StatusId { get; init; }

    /// <summary>
    /// Gets the user who moved it.
    /// </summary>
    public ClaimsPrincipal User { get; init; }
}
