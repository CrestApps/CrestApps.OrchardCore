namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// A named way the site can look, such as "Standard" or "Holiday": its templates, stylesheets, scripts and other items
/// as they are being worked on. The site shows at most one profile, as it was when it was last published.
/// </summary>
public sealed class ThemeProfile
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
    /// Gets or sets the items of the profile as they are being worked on.
    /// </summary>
    public List<ThemeProfileItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the UTC time the profile was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the profile or one of its items was last changed.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who last changed the profile or one of its items.
    /// </summary>
    public string ModifiedBy { get; set; }

    /// <summary>
    /// Gets or sets a value that changes with every change to the items.
    /// </summary>
    public string Revision { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the version that was published last, or <see langword="null"/> when the profile
    /// was never published.
    /// </summary>
    public string LastPublishedVersionId { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the profile was published last.
    /// </summary>
    public DateTime? LastPublishedUtc { get; set; }

    /// <summary>
    /// Gets or sets the hash of the items when they were published last.
    /// </summary>
    public string LastPublishedFingerprint { get; set; }

    /// <summary>
    /// Gets or sets the starter design the profile was made from, or <see langword="null"/>.
    /// </summary>
    public ThemeProfileStarterDesign StarterDesign { get; set; }

    /// <summary>
    /// Gets a hash of the profile's items, in no particular order.
    /// </summary>
    public string GetFingerprint()
        => string.Join('|', Items.Select(item => $"{item.ItemId}:{item.GetFingerprint()}").Order(StringComparer.Ordinal)).GetHashText();
}
