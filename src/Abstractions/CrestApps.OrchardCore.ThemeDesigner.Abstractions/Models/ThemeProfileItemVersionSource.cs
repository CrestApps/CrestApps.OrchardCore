using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// How an item came to be like it is in one of its versions.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ThemeProfileItemVersionSource>))]
public enum ThemeProfileItemVersionSource
{
    /// <summary>
    /// Someone saved it.
    /// </summary>
    Saved,

    /// <summary>
    /// It was copied from the site's own item, or from another profile.
    /// </summary>
    Copied,

    /// <summary>
    /// It was rolled back to an earlier version of the item.
    /// </summary>
    RolledBack,

    /// <summary>
    /// It was taken back from a published version of the profile.
    /// </summary>
    Restored,

    /// <summary>
    /// A recipe brought it.
    /// </summary>
    Imported,

    /// <summary>
    /// A starter design made it.
    /// </summary>
    StarterDesign,
}
