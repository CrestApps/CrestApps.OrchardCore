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
