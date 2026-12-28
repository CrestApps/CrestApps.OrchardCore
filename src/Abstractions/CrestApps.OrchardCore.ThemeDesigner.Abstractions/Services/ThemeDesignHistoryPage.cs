namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A page of the history of a template or site resource.
/// </summary>
public sealed class ThemeDesignHistoryPage
{
    /// <summary>
    /// Gets or sets the versions, newest first.
    /// </summary>
    public IReadOnlyList<ThemeDesignVersionSummary> Versions { get; set; } = [];

    /// <summary>
    /// Gets or sets how many versions the history holds.
    /// </summary>
    public int TotalCount { get; set; }

    /// <summary>
    /// Gets or sets whether a template or resource by this name is live now.
    /// </summary>
    public bool IsLive { get; set; }

    /// <summary>
    /// Gets or sets whether what is live now is not the newest version, because it was changed somewhere else, such as
    /// on Orchard Core's own templates page.
    /// </summary>
    public bool ChangedElsewhere { get; set; }
}
