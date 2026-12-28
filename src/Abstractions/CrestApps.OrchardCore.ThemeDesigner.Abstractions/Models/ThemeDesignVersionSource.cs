using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// How a version in the history of a template or site resource came to be live.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ThemeDesignVersionSource>))]
public enum ThemeDesignVersionSource
{
    /// <summary>
    /// It was live before its history began, and was kept when something first replaced it.
    /// </summary>
    Original,

    /// <summary>
    /// A draft was published.
    /// </summary>
    Published,

    /// <summary>
    /// An earlier version was restored.
    /// </summary>
    Restored,

    /// <summary>
    /// The item was removed from its history page, so the theme's own file is used again.
    /// </summary>
    Removed,

    /// <summary>
    /// It was changed somewhere else, such as on Orchard Core's own templates page or by a recipe, and was kept when
    /// something here replaced it.
    /// </summary>
    ChangedElsewhere,
}
