namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// The editor of a board event: the kind of board source it starts for.
/// </summary>
public class BoardEventViewModel
{
    /// <summary>
    /// Gets or sets the source's kind, or empty for every source.
    /// </summary>
    public string Source { get; set; }
}
