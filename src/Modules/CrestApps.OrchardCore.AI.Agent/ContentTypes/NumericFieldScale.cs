using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.AI.Agent.ContentTypes;

/// <summary>
/// The number of decimals a Numeric field accepts. Orchard Core's own default is none, which refuses a price such as 4.50,
/// and a model that meets the refusal tends to store 450 instead.
/// </summary>
internal static class NumericFieldScale
{
    /// <summary>
    /// The name of the field type.
    /// </summary>
    public const string FieldTypeName = "NumericField";

    /// <summary>
    /// The decimals a new field gets when the call doesn't say. Whole numbers are still stored and shown as they are.
    /// </summary>
    public const int Default = 2;

    private const string SettingsName = "NumericFieldSettings";

    private const string ScaleName = "Scale";

    /// <summary>
    /// Adds the default scale to the settings of a new Numeric field that don't give one.
    /// </summary>
    /// <param name="settings">The settings of the field, or <see langword="null"/>.</param>
    /// <returns>The settings, and whether the default was added.</returns>
    public static (JsonObject Settings, bool Added) AddDefault(JsonObject settings)
    {
        settings ??= [];

        if (settings[SettingsName] is not JsonObject numeric)
        {
            numeric = [];
            settings[SettingsName] = numeric;
        }

        if (numeric[ScaleName] is not null)
        {
            return (settings, false);
        }

        numeric[ScaleName] = Default;

        return (settings, true);
    }

    /// <summary>
    /// Finds the numbers in a content item that have more decimals than their field accepts, so the model raises the scale
    /// instead of changing the number.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="payload">The JSON of the content item, with the items nested in it.</param>
    /// <param name="contentType">The content type of the content item.</param>
    /// <returns>A sentence that says what to do, or <see langword="null"/> when every number fits.</returns>
    public static async Task<string> GetAdviceAsync(IContentDefinitionManager contentDefinitionManager, JsonObject payload, string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentDefinitionManager);
        ArgumentNullException.ThrowIfNull(payload);

        var fields = new SortedSet<string>(StringComparer.Ordinal);

        await AddAsync(payload, contentType);

        foreach (var nested in ContentItemEditAuthorization.GetNestedItems(payload))
        {
            await AddAsync(nested, ContentItemEditAuthorization.GetString(nested, nameof(ContentItem.ContentType)));
        }

        return fields.Count == 0
            ? null
            : $"Do not change a number to make it fit. These fields accept fewer decimals than the numbers you sent: {string.Join(", ", fields)}. Raise the field's Scale first, with saveContentPartField and the settings {{\"{SettingsName}\": {{\"{ScaleName}\": 2}}}}, and then save the item with the same numbers.";

        async Task AddAsync(JsonObject item, string typeName)
        {
            var definition = string.IsNullOrEmpty(typeName) ? null : await contentDefinitionManager.GetTypeDefinitionAsync(typeName);

            foreach (var part in definition?.Parts ?? [])
            {
                if (item[part.Name] is not JsonObject partContent)
                {
                    continue;
                }

                foreach (var field in part.PartDefinition?.Fields ?? [])
                {
                    if (field.FieldDefinition?.Name == FieldTypeName &&
                        (partContent[field.Name] as JsonObject)?["Value"] is JsonValue value &&
                        TryReadNumber(value, out var number) &&
                        GetScale(field) is var scale &&
                        decimal.Round(number, scale) != number)
                    {
                        fields.Add($"{field.Name} of {part.Name} (Scale {scale})");
                    }
                }
            }
        }
    }

    private static int GetScale(ContentPartFieldDefinition field)
        => (field.Settings?[SettingsName] as JsonObject)?[ScaleName] is JsonValue value && TryReadNumber(value, out var scale)
            ? Math.Clamp((int)scale, 0, 28)
            : 0;

    private static bool TryReadNumber(JsonValue value, out decimal number)
        => decimal.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
}
