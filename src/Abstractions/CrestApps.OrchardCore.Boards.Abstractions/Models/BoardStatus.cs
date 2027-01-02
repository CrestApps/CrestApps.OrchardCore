namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// A status value of a board source, which board columns are made of: a ticket status, an opportunity stage.
/// </summary>
public sealed class BoardStatus
{
    /// <summary>
    /// Gets the status's id.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the status's name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the status's color (a hex color or a color name), if any.
    /// </summary>
    public string Color { get; init; }

    /// <summary>
    /// Gets the group of the status the source moves records between, such as a ticket status's category; the board
    /// greys out the columns a card can't reach (<see cref="Services.IBoardSource.GetTransitionsAsync"/>).
    /// </summary>
    public string Group { get; init; }

    /// <summary>
    /// Gets whether records in the status are done for good (a closed ticket), so a board need not show them: the board
    /// does not warn that the status is in no column.
    /// </summary>
    public bool IsFinal { get; init; }
}
