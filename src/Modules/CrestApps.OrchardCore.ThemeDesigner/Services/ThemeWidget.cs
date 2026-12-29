using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What a widget of a profile consists of. It is kept in the item's properties, so it is previewed, published, restored
/// and rolled back with everything else in the profile, and there is never a content item of it in the site's content.
/// </summary>
internal sealed class ThemeWidget
{
    /// <summary>
    /// Gets or sets the name of the layer of the profile that says when it shows.
    /// </summary>
    public string Layer { get; set; }

    /// <summary>
    /// Gets or sets the zone of the layout it renders in.
    /// </summary>
    public string Zone { get; set; }

    /// <summary>
    /// Gets or sets the order in the zone, smallest first.
    /// </summary>
    public double Position { get; set; }

    /// <summary>
    /// Gets or sets whether the item's name renders above it, as a heading.
    /// </summary>
    public bool ShowName { get; set; }

    /// <summary>
    /// Gets or sets the content.
    /// </summary>
    public ContentItem ContentItem { get; set; }
}
