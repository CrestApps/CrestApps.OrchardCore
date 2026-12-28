using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A version of an item, without its content, as its history lists it.
/// </summary>
public sealed class ThemeDesignVersionSummary
{
    /// <summary>
    /// Gets or sets the identifier of the version.
    /// </summary>
    public string VersionId { get; set; }

    /// <summary>
    /// Gets or sets whether nothing was live by this name.
    /// </summary>
    public bool Removed { get; set; }

    /// <summary>
    /// Gets or sets how the version came to be live.
    /// </summary>
    public ThemeDesignVersionSource Source { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the version was recorded.
    /// </summary>
    public DateTime RecordedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who made the version live, or <see langword="null"/> when that is not known.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the length of the version's source text, in characters.
    /// </summary>
    public int Length { get; set; }

    /// <summary>
    /// Gets or sets whether the version is the one that is live now.
    /// </summary>
    public bool IsLive { get; set; }
}
