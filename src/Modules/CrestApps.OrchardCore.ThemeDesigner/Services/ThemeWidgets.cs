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
using OrchardCore.Rules;
using OrchardCore.Rules.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads and writes the widgets of a profile.
/// </summary>
internal sealed class ThemeWidgets
{
    // The content of the published profile is one instance for as long as it is published, so its widgets are read once.
    private static readonly ConditionalWeakTable<ThemeProfileContent, IReadOnlyList<(ThemeProfileItem Item, ThemeWidget Widget)>> _read = [];

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IConditionIdGenerator _conditionIdGenerator;
    private readonly JsonSerializerOptions _serializerOptions;
    private readonly ILogger _logger;

    public ThemeWidgets(
        IContentDefinitionManager contentDefinitionManager,
        IConditionIdGenerator conditionIdGenerator,
        IOptions<DocumentJsonSerializerOptions> serializerOptions,
        ILogger<ThemeWidgets> logger)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _conditionIdGenerator = conditionIdGenerator;
        _serializerOptions = serializerOptions.Value.SerializerOptions;
        _logger = logger;
    }

    /// <summary>
    /// Reads a widget, or returns <see langword="null"/> when it can't be read, for example because the feature that
    /// brings one of its conditions is off. Such a widget never shows, rather than showing where it shouldn't.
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

            if (widget?.ContentItem is null)
            {
                return null;
            }

            if (widget.Rule is not null && HasUnknownCondition(widget.Rule))
            {
                _logger.LogWarning("The widget '{Name}' of an appearance profile has a condition of a feature that is off, so no page shows it.", item.Name.SanitizeLogValue());

                return null;
            }

            return widget;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "The widget '{Name}' of an appearance profile can't be read, so no page shows it.", item.Name.SanitizeLogValue());

            return null;
        }
    }

    // A condition no feature knows is read as a bare one without its settings, which saving the widget would then lose.
    private static bool HasUnknownCondition(ConditionGroup group)
        => group.Conditions.Any(condition => condition.GetType() == typeof(Condition) || condition is ConditionGroup inner && HasUnknownCondition(inner));

    /// <summary>
    /// Writes a widget to an item.
    /// </summary>
    /// <param name="item">The item of the profile.</param>
    /// <param name="widget">The widget.</param>
    public void Write(ThemeProfileItem item, ThemeWidget widget)
    {
        widget.Rule ??= new Rule();

        if (string.IsNullOrEmpty(widget.Rule.ConditionId))
        {
            _conditionIdGenerator.GenerateUniqueId(widget.Rule);
        }

        item.Properties = (JsonObject)JsonSerializer.SerializeToNode(widget, _serializerOptions);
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
