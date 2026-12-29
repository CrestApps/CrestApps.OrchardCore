namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A profile without its items, as the list of profiles shows it.
/// </summary>
public sealed class ThemeProfileSummary
{
    /// <summary>
    /// Gets or sets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the profile is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets how many items the profile has.
    /// </summary>
    public int ItemCount { get; set; }

    /// <summary>
    /// Gets or sets whether the site shows this profile.
    /// </summary>
    public bool IsPublished { get; set; }

    /// <summary>
    /// Gets or sets whether the items were changed after they were last published, or were never published.
    /// </summary>
    public bool HasUnpublishedChanges { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the profile was last published, if ever.
    /// </summary>
    public DateTime? LastPublishedUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the user sees this profile while browsing the site.
    /// </summary>
    public bool IsPreviewed { get; set; }

    /// <summary>
    /// Gets or sets whether it is the profile the user works on, which the AI's changes go to.
    /// </summary>
    public bool IsCurrent { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the profile or one of its items was last changed.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who made that change.
    /// </summary>
    public string ModifiedBy { get; set; }
}
