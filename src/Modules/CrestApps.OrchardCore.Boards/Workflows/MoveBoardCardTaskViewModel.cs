namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// The Liquid fields of <see cref="MoveBoardCardTask"/>.
/// </summary>
public class MoveBoardCardTaskViewModel
{
    /// <summary>
    /// Gets or sets the board's id.
    /// </summary>
    public string BoardId { get; set; }

    /// <summary>
    /// Gets or sets the record's id.
    /// </summary>
    public string CardId { get; set; }

    /// <summary>
    /// Gets or sets the column's id or name.
    /// </summary>
    public string Column { get; set; }

    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public string StatusId { get; set; }
}
