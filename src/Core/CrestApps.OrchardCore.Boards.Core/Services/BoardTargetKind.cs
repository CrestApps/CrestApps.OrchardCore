namespace CrestApps.OrchardCore.Boards.Core.Services;

/// <summary>
/// What a card dropped on a column does.
/// </summary>
public enum BoardTargetKind
{
    /// <summary>
    /// The record gets <see cref="BoardTarget.StatusId"/>.
    /// </summary>
    Status,

    /// <summary>
    /// The record is already in the column (or the status chosen); nothing changes.
    /// </summary>
    Unchanged,

    /// <summary>
    /// The column has several statuses and no default: one of <see cref="BoardTarget.Choices"/> has to be chosen.
    /// </summary>
    Choose,

    /// <summary>
    /// The status chosen isn't one of the column's.
    /// </summary>
    NotInColumn,

    /// <summary>
    /// The column has no status that still exists.
    /// </summary>
    NoStatus,
}
