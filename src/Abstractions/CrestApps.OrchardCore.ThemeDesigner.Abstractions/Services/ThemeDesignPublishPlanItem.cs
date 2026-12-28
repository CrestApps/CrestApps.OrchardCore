namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A change that would be published.
/// </summary>
public sealed class ThemeDesignPublishPlanItem
{
    /// <summary>
    /// Gets or sets the change.
    /// </summary>
    public ThemeDesignChange Change { get; set; }

    /// <summary>
    /// Gets or sets why the change goes along, or <see langword="null"/> when it was chosen.
    /// </summary>
    public string RequiredBecause { get; set; }

    /// <summary>
    /// Gets or sets whether the live version changed after this draft change was started, so publishing overwrites that
    /// newer version.
    /// </summary>
    public bool HasConflict { get; set; }
}
