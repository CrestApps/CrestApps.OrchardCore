using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// Which items of a content type a section of the home page shows.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ThemeStarterDesignSectionOrder>))]
public enum ThemeStarterDesignSectionOrder
{
    /// <summary>
    /// The ones published last.
    /// </summary>
    Newest,

    /// <summary>
    /// The first ones, in the order of the list they are in.
    /// </summary>
    ListOrder,

    /// <summary>
    /// The ones with a date to come, the soonest first.
    /// </summary>
    Upcoming,
}
