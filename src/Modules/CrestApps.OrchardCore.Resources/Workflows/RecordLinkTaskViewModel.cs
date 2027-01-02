namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// The Liquid fields of the record link tasks.
/// </summary>
public class RecordLinkTaskViewModel
{
    /// <summary>
    /// Gets or sets the first record, written Kind:Id.
    /// </summary>
    public string From { get; set; }

    /// <summary>
    /// Gets or sets the second record, written Kind:Id.
    /// </summary>
    public string To { get; set; }

    /// <summary>
    /// Gets or sets the link kind.
    /// </summary>
    public string Kind { get; set; }
}
