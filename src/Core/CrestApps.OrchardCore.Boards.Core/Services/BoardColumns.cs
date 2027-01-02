using CrestApps.OrchardCore.Boards.Models;

namespace CrestApps.OrchardCore.Boards.Core.Services;

/// <summary>
/// How a board's columns map to statuses: the column a record shows in, and the status a card dropped on a column gets.
/// </summary>
public static class BoardColumns
{
    /// <summary>
    /// Returns the column that shows records in a status.
    /// </summary>
    /// <param name="board">The board.</param>
    /// <param name="statusId">The status.</param>
    /// <returns>The column, or <see langword="null"/> when no column has the status.</returns>
    public static BoardColumn ColumnOf(Board board, string statusId)
    {
        ArgumentNullException.ThrowIfNull(board);

        return string.IsNullOrEmpty(statusId)
            ? null
            : board.Columns?.FirstOrDefault(column => column.StatusIds?.Contains(statusId, StringComparer.Ordinal) == true);
    }

    /// <summary>
    /// Returns the status a card dropped on a column gets: the one chosen, the column's default, or its only status. A
    /// card dropped on the column it is already in stays as it is; a column with several statuses and no default asks.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <param name="existingStatusIds">The statuses that exist, in the source's order.</param>
    /// <param name="currentStatusId">The record's status now.</param>
    /// <param name="chosenStatusId">The status chosen, if any.</param>
    /// <returns>What the drop does.</returns>
    public static BoardTarget Target(BoardColumn column, IReadOnlyList<string> existingStatusIds, string currentStatusId, string chosenStatusId)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(existingStatusIds);

        var statuses = existingStatusIds.Where(id => column.StatusIds?.Contains(id, StringComparer.Ordinal) == true).ToList();

        if (statuses.Count == 0)
        {
            return new BoardTarget(BoardTargetKind.NoStatus);
        }

        if (!string.IsNullOrEmpty(chosenStatusId))
        {
            if (!statuses.Contains(chosenStatusId, StringComparer.Ordinal))
            {
                return new BoardTarget(BoardTargetKind.NotInColumn);
            }

            return string.Equals(chosenStatusId, currentStatusId, StringComparison.Ordinal)
                ? new BoardTarget(BoardTargetKind.Unchanged, chosenStatusId)
                : new BoardTarget(BoardTargetKind.Status, chosenStatusId);
        }

        // Dropped back on its own column: nothing to change, and nothing to ask.
        if (!string.IsNullOrEmpty(currentStatusId) && statuses.Contains(currentStatusId, StringComparer.Ordinal))
        {
            return new BoardTarget(BoardTargetKind.Unchanged, currentStatusId);
        }

        if (!string.IsNullOrEmpty(column.DefaultStatusId) && statuses.Contains(column.DefaultStatusId, StringComparer.Ordinal))
        {
            return new BoardTarget(BoardTargetKind.Status, column.DefaultStatusId);
        }

        return statuses.Count == 1
            ? new BoardTarget(BoardTargetKind.Status, statuses[0])
            : new BoardTarget(BoardTargetKind.Choose, Choices: statuses);
    }

    /// <summary>
    /// Returns whether a user may open a board: it is shared with everybody, it is theirs, or it is shared with one of
    /// their teams.
    /// </summary>
    /// <param name="board">The board.</param>
    /// <param name="userId">The user.</param>
    /// <param name="teamIds">The user's teams.</param>
    /// <returns>Whether they may.</returns>
    public static bool IsVisible(Board board, string userId, IReadOnlySet<string> teamIds)
    {
        ArgumentNullException.ThrowIfNull(board);

        if (!string.IsNullOrEmpty(board.SharedWithTeamId) && teamIds?.Contains(board.SharedWithTeamId) == true)
        {
            return true;
        }

        return string.IsNullOrEmpty(board.OwnerId)
            ? string.IsNullOrEmpty(board.SharedWithTeamId)
            : !string.IsNullOrEmpty(userId) && string.Equals(board.OwnerId, userId, StringComparison.Ordinal);
    }
}
