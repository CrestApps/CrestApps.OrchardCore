namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What publishing some changes of a draft would do, worked out before anything is published.
/// </summary>
public sealed class ThemeDesignPublishPlan
{
    /// <summary>
    /// Gets or sets the changes that would be published: the chosen ones and the ones they need.
    /// </summary>
    public IReadOnlyList<ThemeDesignPublishPlanItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets why the changes can't be published, or an empty list when they can.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets or sets a token that stands for these changes and for what is live now. Publishing with it fails when either
    /// has changed since, so nobody publishes something else than what they reviewed.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets whether publishing would overwrite a version that went live after the draft change was started.
    /// </summary>
    public bool HasConflicts => Items.Any(item => item.HasConflict);

    /// <summary>
    /// Gets whether the changes can be published.
    /// </summary>
    public bool CanPublish => Errors.Count == 0 && Items.Count > 0;
}
