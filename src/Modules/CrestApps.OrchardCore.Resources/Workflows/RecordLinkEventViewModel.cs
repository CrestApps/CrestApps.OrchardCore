namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// The editor of a record link event.
/// </summary>
public class RecordLinkEventViewModel
{
    /// <summary>
    /// Gets or sets the link kind, or empty for every kind.
    /// </summary>
    public string LinkKind { get; set; }

    /// <summary>
    /// Gets or sets the record kind either end must have, or empty for any.
    /// </summary>
    public string RecordKind { get; set; }
}
