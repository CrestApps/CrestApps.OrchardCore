using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads and writes the widgets of a profile.
/// </summary>
internal sealed class ThemeWidgets
{
    // The content of the published profile is one instance for as long as it is published, so its widgets are read once.
    private static readonly ConditionalWeakTable<ThemeProfileContent, IReadOnlyList<(ThemeProfileItem Item, ThemeWidget Widget)>> _read = [];

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly JsonSerializerOptions _serializerOptions;
    private readonly ILogger _logger;

    public ThemeWidgets(
        IContentDefinitionManager contentDefinitionManager,
        IOptions<DocumentJsonSerializerOptions> serializerOptions,
        ILogger<ThemeWidgets> logger)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _serializerOptions = serializerOptions.Value.SerializerOptions;
        _logger = logger;
    }

    /// <summary>
    /// Reads a widget, or returns <see langword="null"/> when it can't be read. Such a widget never shows.
    /// </summary>
    /// <param name="item">The item of the profile.</param>
    public ThemeWidget Read(ThemeProfileItem item)
    {
        if (item.Kind != ThemeProfileItemKinds.Widget || item.Properties is null)
        {
            return null;
        }

        try
        {
            var widget = item.Properties.Deserialize<ThemeWidget>(_serializerOptions);

            return widget?.ContentItem is null ? null : widget;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "The widget '{Name}' of an appearance profile can't be read, so no page shows it.", item.Name.SanitizeLogValue());

            return null;
        }
    }

    /// <summary>
    /// Writes a widget to an item.
    /// </summary>
    /// <param name="item">The item of the profile.</param>
    /// <param name="widget">The widget.</param>
    public void Write(ThemeProfileItem item, ThemeWidget widget)
        => item.Properties = (JsonObject)JsonSerializer.SerializeToNode(widget, _serializerOptions);

    /// <summary>
    /// Puts a widget at a place in a zone, between those that are there. Only the widget itself changes, unless its new
    /// neighbors have the same order, which leaves no place between them.
    /// </summary>
    /// <param name="content">The items of the profile.</param>
    /// <param name="itemId">The identifier of the widget.</param>
    /// <param name="zone">The zone.</param>
    /// <param name="index">How many widgets of the zone come before it.</param>
    /// <returns>The items that changed, or none when the profile has no such widget.</returns>
    public IReadOnlyList<ThemeProfileItem> Place(ThemeProfileContent content, string itemId, string zone, int index)
    {
        var widgets = List(content);

        if (widgets.FirstOrDefault(entry => entry.Item.ItemId == itemId) is not { Item: not null } moved)
        {
            return [];
        }

        var inZone = widgets.Where(entry => entry.Item != moved.Item && string.Equals(entry.Widget.Zone, zone, StringComparison.OrdinalIgnoreCase)).ToList();

        index = Math.Clamp(index, 0, inZone.Count);

        double? previous = index > 0 ? inZone[index - 1].Widget.Position : null;
        double? next = index < inZone.Count ? inZone[index].Widget.Position : null;
        var position = (previous, next) switch
        {
            (null, null) => 0,
            (null, _) => Math.Ceiling(next.Value) - 1,
            (_, null) => Math.Floor(previous.Value) + 1,
            _ => (previous.Value + next.Value) / 2,
        };

        if ((previous is null || previous < position) && (next is null || position < next))
        {
            return [CreateMoved(moved.Item, zone, position)];
        }

        inZone.Insert(index, moved);

        return inZone
            .Select((entry, order) => (entry.Item, entry.Widget, Order: order))
            .Where(entry => entry.Item == moved.Item || entry.Widget.Position != entry.Order)
            .Select(entry => CreateMoved(entry.Item, zone, entry.Order))
            .ToArray();
    }

    private ThemeProfileItem CreateMoved(ThemeProfileItem item, string zone, double position)
    {
        var moved = item.Clone();
        var widget = Read(moved);

        widget.Zone = zone;
        widget.Position = position;
        Write(moved, widget);

        return moved;
    }

    /// <summary>
    /// Lists the widgets of a profile that can be read, in the order they render in their zones.
    /// </summary>
    /// <param name="content">The items of the profile.</param>
    public IReadOnlyList<(ThemeProfileItem Item, ThemeWidget Widget)> List(ThemeProfileContent content)
        => _read.GetValue(content, _ => content
            .OfKind(ThemeProfileItemKinds.Widget)
            .Where(item => !item.Hidden)
            .Select(item => (Item: item, Widget: Read(item)))
            .Where(entry => !string.IsNullOrEmpty(entry.Widget?.Zone))
            .OrderBy(entry => entry.Widget.Position)
            .ThenBy(entry => entry.Item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    /// <summary>
    /// Gets the definition of a widget type, or <see langword="null"/> when there is no such type any more or it isn't a
    /// widget.
    /// </summary>
    /// <param name="contentType">The name of the content type.</param>
    public async Task<ContentTypeDefinition> GetTypeAsync(string contentType)
        => !string.IsNullOrEmpty(contentType) &&
            await _contentDefinitionManager.GetTypeDefinitionAsync(contentType) is { } definition &&
            definition.StereotypeEquals("Widget")
                ? definition
                : null;
}
