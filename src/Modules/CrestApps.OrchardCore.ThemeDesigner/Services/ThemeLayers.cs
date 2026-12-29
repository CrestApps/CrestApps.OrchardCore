using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Json;
using OrchardCore.Rules;
using OrchardCore.Rules.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Reads and writes the layers of a profile.
/// </summary>
internal sealed class ThemeLayers
{
    // The content of the published profile is one instance for as long as it is published, so its layers are read once.
    private static readonly ConditionalWeakTable<ThemeProfileContent, IReadOnlyDictionary<string, Rule>> _rules = [];

    private readonly IConditionIdGenerator _conditionIdGenerator;
    private readonly JsonSerializerOptions _serializerOptions;
    private readonly ILogger _logger;

    public ThemeLayers(
        IConditionIdGenerator conditionIdGenerator,
        IOptions<DocumentJsonSerializerOptions> serializerOptions,
        ILogger<ThemeLayers> logger)
    {
        _conditionIdGenerator = conditionIdGenerator;
        _serializerOptions = serializerOptions.Value.SerializerOptions;
        _logger = logger;
    }

    /// <summary>
    /// Reads a layer, or returns <see langword="null"/> when it can't be read, for example because the feature that
    /// brings one of its conditions is off. Its widgets then never show, rather than showing where they shouldn't.
    /// </summary>
    /// <param name="item">The item of the profile.</param>
    public ThemeLayer Read(ThemeProfileItem item)
    {
        if (item.Kind != ThemeProfileItemKinds.Layer)
        {
            return null;
        }

        try
        {
            var layer = item.Properties?.Deserialize<ThemeLayer>(_serializerOptions) ?? new ThemeLayer();

            layer.LayerRule ??= new Rule();

            if (HasUnknownCondition(layer.LayerRule))
            {
                _logger.LogWarning("The layer '{Name}' of an appearance profile has a condition of a feature that is off, so no page shows its widgets.", item.Name.SanitizeLogValue());

                return null;
            }

            return layer;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "The layer '{Name}' of an appearance profile can't be read, so no page shows its widgets.", item.Name.SanitizeLogValue());

            return null;
        }
    }

    /// <summary>
    /// Writes a layer to an item, and names the conditions that have no identifier yet, by which the editor finds them.
    /// </summary>
    /// <param name="item">The item of the profile.</param>
    /// <param name="layer">The layer.</param>
    public void Write(ThemeProfileItem item, ThemeLayer layer)
    {
        layer.LayerRule ??= new Rule();
        Identify(layer.LayerRule);

        item.Properties = (JsonObject)JsonSerializer.SerializeToNode(layer, _serializerOptions);
    }

    /// <summary>
    /// Gets the conditions of the layers of a profile that can be read, by the name of the layer.
    /// </summary>
    /// <param name="content">The items of the profile.</param>
    public IReadOnlyDictionary<string, Rule> GetRules(ThemeProfileContent content)
        => _rules.GetValue(content, _ => content
            .OfKind(ThemeProfileItemKinds.Layer)
            .Where(item => !item.Hidden)
            .Select(item => (item.Name, Layer: Read(item)))
            .Where(entry => entry.Layer is not null)
            .DistinctBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(entry => entry.Name, entry => entry.Layer.LayerRule, StringComparer.OrdinalIgnoreCase));

    // A condition no feature knows is read as a bare one without its settings, which saving the layer would then lose.
    private static bool HasUnknownCondition(ConditionGroup group)
        => group.Conditions.Any(condition => condition.GetType() == typeof(Condition) || condition is ConditionGroup inner && HasUnknownCondition(inner));

    private void Identify(Condition condition)
    {
        if (string.IsNullOrEmpty(condition.ConditionId))
        {
            _conditionIdGenerator.GenerateUniqueId(condition);
        }

        if (condition is ConditionGroup group)
        {
            foreach (var inner in group.Conditions)
            {
                Identify(inner);
            }
        }
    }
}
