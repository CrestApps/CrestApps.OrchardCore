namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A column of a board: the cards in one or more status values of the board's source, such as a <em>Pending</em>
/// column for <em>Waiting for the requester</em> and <em>Waiting for a third party</em>.
/// </summary>
public sealed class BoardColumn
{
    /// <summary>
    /// Gets or sets the column's id, unique on its board.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the column's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the status values whose cards the column shows. A status is in one column of a board at most.
    /// </summary>
    public List<string> StatusIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the status a card dropped on the column gets when the column has several; empty asks which one.
    /// </summary>
    public string DefaultStatusId { get; set; }

    /// <summary>
    /// Gets or sets the work-in-progress limit: how many cards the column should hold at most. The header shows when it
    /// holds more and a move past it warns; it never refuses a move. Empty sets no limit.
    /// </summary>
    public int? Limit { get; set; }
}
