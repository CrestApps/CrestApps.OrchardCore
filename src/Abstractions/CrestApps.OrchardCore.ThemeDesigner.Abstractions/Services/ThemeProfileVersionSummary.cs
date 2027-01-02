namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A published version of a profile, without its items.
/// </summary>
public sealed class ThemeProfileVersionSummary
{
    /// <summary>
    /// Gets or sets the identifier of the version.
    /// </summary>
    public string VersionId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets which publish of the profile it was, starting with 1.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets how many items it has.
    /// </summary>
    public int ItemCount { get; set; }

    /// <summary>
    /// Gets or sets the UTC time it was published.
    /// </summary>
    public DateTime PublishedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who published it.
    /// </summary>
    public string PublishedBy { get; set; }

    /// <summary>
    /// Gets or sets whether the site shows this version.
    /// </summary>
    public bool IsLive { get; set; }
}
