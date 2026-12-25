namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// What the viewer narrows a board to for a while, without changing the board.
/// </summary>
public sealed class BoardFilter
{
    /// <summary>
    /// Gets or sets the text to find in the number or title.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets whose cards to show: <see cref="BoardsConstants.Assignees.Me"/>,
    /// <see cref="BoardsConstants.Assignees.Unassigned"/>, or empty for the board's own.
    /// </summary>
    public string Assignee { get; set; }
}

/// <summary>
/// The cards a board source is asked for: those of one column of a board, as one viewer may see them.
/// </summary>
public sealed class BoardCardQuery
{
    /// <summary>
    /// Gets the board, with its filter and swimlane field.
    /// </summary>
    public Board Board { get; init; }

    /// <summary>
    /// Gets the column.
    /// </summary>
    public BoardColumn Column { get; init; }

    /// <summary>
    /// Gets the column's statuses that still exist, in the source's order; never empty.
    /// </summary>
    public IReadOnlyList<string> StatusIds { get; init; } = [];

    /// <summary>
    /// Gets what the viewer narrows the board to, if anything.
    /// </summary>
    public BoardFilter Filter { get; init; }

    /// <summary>
    /// Gets how many cards to return at most; the total still counts them all.
    /// </summary>
    public int Take { get; init; } = BoardsConstants.CardsPerColumn;
}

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

/// <summary>
/// Where a card stands for a viewer, before it is moved.
/// </summary>
public sealed class BoardCardState
{
    /// <summary>
    /// Gets the record's id.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets how messages name the record, such as <em>ticket T-00042</em>.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the record's status now.
    /// </summary>
    public string StatusId { get; init; }

    /// <summary>
    /// Gets whether the viewer may change the record.
    /// </summary>
    public bool CanEdit { get; init; }
}

/// <summary>
/// A move a board asks its source to make: one record to one status of a column.
/// </summary>
public sealed class BoardSourceMove
{
    /// <summary>
    /// Gets the board, whose name the source may give as the reason.
    /// </summary>
    public Board Board { get; init; }

    /// <summary>
    /// Gets the column the card was dropped on.
    /// </summary>
    public BoardColumn Column { get; init; }

    /// <summary>
    /// Gets the record.
    /// </summary>
    public string CardId { get; init; }

    /// <summary>
    /// Gets the status the record moves to: one of the column's.
    /// </summary>
    public string StatusId { get; init; }
}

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

/// <summary>
/// A card dropped on a column of a board, as the board page sends it.
/// </summary>
public sealed class BoardMove
{
    /// <summary>
    /// Gets or sets the card's record.
    /// </summary>
    public string CardId { get; set; }

    /// <summary>
    /// Gets or sets the column it was dropped on.
    /// </summary>
    public string ColumnId { get; set; }

    /// <summary>
    /// Gets or sets the status chosen, when the column has several; empty takes the column's default or asks.
    /// </summary>
    public string StatusId { get; set; }

    /// <summary>
    /// Gets or sets the status the board showed the card in. When the record's status changed since, the move is
    /// refused, so nobody undoes a change they never saw. Empty skips the check.
    /// </summary>
    public string ShownStatusId { get; set; }
}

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
