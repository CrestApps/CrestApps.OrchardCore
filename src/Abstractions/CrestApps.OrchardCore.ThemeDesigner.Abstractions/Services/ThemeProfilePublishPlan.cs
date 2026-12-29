namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What publishing a profile does.
/// </summary>
public sealed class ThemeProfilePublishPlan
{
    /// <summary>
    /// Gets or sets the profile.
    /// </summary>
    public ThemeProfileSummary Profile { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile the site shows now, or <see langword="null"/> when it shows none.
    /// </summary>
    public string PublishedName { get; set; }

    /// <summary>
    /// Gets or sets what changes for visitors.
    /// </summary>
    public IReadOnlyList<ThemeProfileChange> Changes { get; set; } = [];

    /// <summary>
    /// Gets or sets why the profile can't be published.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets or sets what identifies this plan. Publishing with it fails when something changed since.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets whether the profile can be published and publishing it does something.
    /// </summary>
    public bool CanPublish => Errors.Count == 0 && (Changes.Count > 0 || !Profile.IsPublished);
}
