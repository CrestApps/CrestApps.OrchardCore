using CrestApps.OrchardCore.ThemeDesigner.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

/// <summary>
/// Lists the versions of a template or site resource without reading their content.
/// </summary>
public sealed class ThemeDesignVersionIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the identifier of the version.
    /// </summary>
    public string VersionId { get; set; }

    /// <summary>
    /// Gets or sets the item the version is of: its kind and its name in upper case, since names ignore case.
    /// </summary>
    public string ItemKey { get; set; }

    /// <summary>
    /// Gets or sets whether nothing was live by this name.
    /// </summary>
    public bool Removed { get; set; }

    /// <summary>
    /// Gets or sets the fingerprint of the version.
    /// </summary>
    public string Fingerprint { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="ThemeDesignVersionSource"/> by name.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the version was recorded.
    /// </summary>
    public DateTime RecordedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who made the version live.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the length of the version's source text, in characters.
    /// </summary>
    public int Length { get; set; }

    /// <summary>
    /// Gets the <see cref="ItemKey"/> of an item.
    /// </summary>
    /// <param name="kind">What the item is.</param>
    /// <param name="name">The template or resource name.</param>
    public static string GetItemKey(ThemeDesignChangeKind kind, string name)
        => $"{kind}:{name?.Trim().ToUpperInvariant()}";
}
