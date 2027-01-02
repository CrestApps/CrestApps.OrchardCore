namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// A profile as it was published once, whole.
/// </summary>
public sealed class ThemeProfileVersion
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
    /// Gets or sets the items that were published.
    /// </summary>
    public List<ThemeProfileItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the starter design the profile had then, with its values, or <see langword="null"/>.
    /// </summary>
    public ThemeProfileStarterDesign StarterDesign { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the version was published.
    /// </summary>
    public DateTime PublishedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who published it.
    /// </summary>
    public string PublishedBy { get; set; }
}
