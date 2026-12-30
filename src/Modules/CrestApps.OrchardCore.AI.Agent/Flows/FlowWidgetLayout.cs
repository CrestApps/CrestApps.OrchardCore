using System.Text.Json.Nodes;
using OrchardCore.Flows.Models;

namespace CrestApps.OrchardCore.AI.Agent.Flows;

/// <summary>
/// Completes the place of a widget in its Flow part, which the content editor gives every widget: how wide it is and how its
/// text is aligned. Themes lay a widget out by it, and squeeze one that has none next to the others.
/// </summary>
internal static class FlowWidgetLayout
{
    private const string MetadataName = nameof(FlowMetadata);

    /// <summary>
    /// Fills in what the widget doesn't say.
    /// </summary>
    /// <param name="widget">The widget, as it is stored in the Flow part.</param>
    /// <param name="stored">The same widget as the site has it, or <see langword="null"/> for a new one.</param>
    public static void Complete(JsonObject widget, JsonObject stored = null)
    {
        ArgumentNullException.ThrowIfNull(widget);

        // Orchard Core's own default is justified text, which tears the words of a short line, such as a heading, apart.
        var values = stored?[MetadataName] as JsonObject ?? JObject.FromObject(new FlowMetadata { Alignment = FlowAlignment.Inherit });

        if (widget[MetadataName] is not JsonObject metadata)
        {
            widget[MetadataName] = values.DeepClone();

            return;
        }

        foreach (var (name, value) in values)
        {
            // Orchard Core reads the names in any case, and a second one would win over what the caller said.
            if (!metadata.Any(said => said.Value is not null && string.Equals(said.Key, name, StringComparison.OrdinalIgnoreCase)))
            {
                metadata[name] = value?.DeepClone();
            }
        }
    }
}
