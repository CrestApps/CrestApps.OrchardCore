using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.AI.Agent.Contents;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.AI.Agent.ContentTypes;

/// <summary>
/// The number of decimals a Numeric field accepts. Orchard Core's own default is none, which refuses a price such as 4.50,
/// and a model that meets the refusal tends to store 450 instead.
/// </summary>
internal static partial class NumericFieldScale
{
    private static readonly HashSet<string> _priceWords = new(StringComparer.OrdinalIgnoreCase) { "price", "cost", "amount", "fee", "fare", "deposit" };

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
    /// Whether a field holds money by its name, such as Price or DeliveryFee, and so needs decimals.
    /// </summary>
    /// <param name="names">The technical name and the display name of the field.</param>
    /// <returns><see langword="true"/> when one of them has such a word.</returns>
    public static bool IsPrice(params string[] names)
        => names.Any(name => name is not null && WordPattern().Matches(name).Any(word => _priceWords.Contains(word.Value.TrimEnd('s'))));

    /// <summary>
    /// Gives the price fields of a content definition recipe that say no scale the one a price needs.
    /// </summary>
    /// <param name="recipe">The recipe, or a part of it.</param>
    /// <returns>The names of the fields that got it.</returns>
    public static List<string> AddToPrices(JsonNode recipe)
    {
        var names = new List<string>();

        Visit(recipe);

        return names;

        void Visit(JsonNode node)
        {
            if (node is JsonArray array)
            {
                foreach (var item in array)
                {
                    Visit(item);
                }
            }
            else if (node is JsonObject value)
            {
                if (value["FieldName"] is JsonValue type && type.ToString() == FieldTypeName && value["Name"] is JsonValue name)
                {
                    var settings = value["Settings"] as JsonObject;
                    var displayName = (settings?["ContentPartFieldSettings"] as JsonObject)?["DisplayName"]?.ToString();

                    if (IsPrice(name.ToString(), displayName) && AddDefault(settings) is (var changed, true))
                    {
                        value["Settings"] ??= changed;
                        names.Add(name.ToString());
                    }

                    return;
                }

                foreach (var property in value.ToArray())
                {
                    Visit(property.Value);
                }
            }
        }
    }

    /// <summary>
    /// Writes the scale of each Numeric field into the JSON of a content definition. Orchard Core leaves a scale of zero
    /// out, and then nothing tells the model that the field takes whole numbers only.
    /// </summary>
    /// <param name="definition">The JSON of the content type or part.</param>
    public static void Show(JsonNode definition)
    {
        if (definition is JsonArray array)
        {
            foreach (var item in array)
            {
                Show(item);
            }
        }
        else if (definition is JsonObject value)
        {
            if ((value["FieldDefinition"] as JsonObject)?["Name"]?.ToString() == FieldTypeName)
            {
                if (value["Settings"] is not JsonObject settings)
                {
                    settings = [];
                    value["Settings"] = settings;
                }

                if (settings[SettingsName] is not JsonObject numeric)
                {
                    numeric = [];
                    settings[SettingsName] = numeric;
                }

                numeric[ScaleName] ??= 0;

                return;
            }

            foreach (var property in value.ToArray())
            {
                Show(property.Value);
            }
        }
    }

    [GeneratedRegex("[A-Z]?[a-z]+|[A-Z]+(?![a-z])")]
    private static partial Regex WordPattern();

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

    /// <summary>
    /// Gets how many decimals a Numeric field accepts.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The scale, zero when the field takes whole numbers only.</returns>
    public static int GetScale(ContentPartFieldDefinition field)
        => (field.Settings?[SettingsName] as JsonObject)?[ScaleName] is JsonValue value && TryReadNumber(value, out var scale)
            ? Math.Clamp((int)scale, 0, 28)
            : 0;

    private static bool TryReadNumber(JsonValue value, out decimal number)
        => decimal.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
}
