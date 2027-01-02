namespace CrestApps.OrchardCore.Boards.ViewModels;

/// <summary>
/// A column in the board editor.
/// </summary>
public class BoardColumnViewModel
{
    /// <summary>
    /// Gets or sets the column's id; empty for a new column.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the statuses.
    /// </summary>
    public IList<string> StatusIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the status a dropped card gets; empty asks.
    /// </summary>
    public string DefaultStatusId { get; set; }

    /// <summary>
    /// Gets or sets the most cards it should hold.
    /// </summary>
    public int? Limit { get; set; }
}
