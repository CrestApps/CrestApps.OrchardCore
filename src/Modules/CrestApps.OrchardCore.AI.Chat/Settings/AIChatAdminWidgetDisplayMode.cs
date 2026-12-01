using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.AI.Chat.Settings;

/// <summary>
/// How the admin chat widget is shown. Stored by name, so a missing or unknown value reads as <see cref="Floating"/>.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<AIChatAdminWidgetDisplayMode>))]
public enum AIChatAdminWidgetDisplayMode
{
    /// <summary>
    /// A small window floats above the page next to its toggle button, and can be dragged and resized.
    /// </summary>
    Floating,

    /// <summary>
    /// A full-height panel docks to the end edge of the screen, and can be widened from its inner edge.
    /// </summary>
    Offcanvas,
}
