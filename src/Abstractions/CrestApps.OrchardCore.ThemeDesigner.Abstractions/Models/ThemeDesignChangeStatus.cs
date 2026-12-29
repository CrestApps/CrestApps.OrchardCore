using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// What a change does to an item.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ThemeDesignChangeStatus>))]
public enum ThemeDesignChangeStatus
{
    /// <summary>
    /// It is new.
    /// </summary>
    Added,

    /// <summary>
    /// It is different.
    /// </summary>
    Changed,

    /// <summary>
    /// It is gone.
    /// </summary>
    Removed,
}
