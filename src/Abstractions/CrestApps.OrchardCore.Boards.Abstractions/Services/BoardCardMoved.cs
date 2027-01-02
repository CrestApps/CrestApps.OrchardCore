using System.Security.Claims;
using CrestApps.OrchardCore.Boards.Models;

namespace CrestApps.OrchardCore.Boards.Services;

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
