namespace CrestApps.OrchardCore.Resources.ViewComponents;

/// <summary>
/// What the record links view component shows.
/// </summary>
public class RecordLinksViewModel
{
    /// <summary>
    /// Gets or sets the heading, or <see langword="null"/> for none.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the links.
    /// </summary>
    public IReadOnlyList<RecordLinkItemViewModel> Links { get; set; } = [];
}
