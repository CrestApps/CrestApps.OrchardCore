using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Reads the contentItem argument of the tool that saves a content item, for the check before the tool and for the tool.
/// </summary>
internal static class ContentItemArgument
{
    /// <summary>
    /// Reads the argument, which a model sends as a JSON object or as the text of one.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="payload">The JSON object.</param>
    /// <returns><see langword="true"/> when the argument holds a JSON object.</returns>
    public static bool TryRead(AIFunctionArguments arguments, out JsonObject payload)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        payload = null;

        string json;

        if (arguments.TryGetFirstString("contentItem", out var text))
        {
            json = text;
        }
        else if (arguments.TryGetFirst("contentItem", out var raw) && raw is JsonElement { ValueKind: JsonValueKind.Object } element)
        {
            json = element.GetRawText();
        }
        else
        {
            return false;
        }

        try
        {
            // Reads only the first complete JSON value, ignoring any trailing characters the model may have appended.
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
            using var document = JsonDocument.ParseValue(ref reader);

            payload = JsonNode.Parse(document.RootElement.GetRawText()) as JsonObject;
        }
        catch (JsonException)
        {
            return false;
        }

        return payload is not null;
    }

    /// <summary>
    /// Gets the text of a property, whatever the case of its name.
    /// </summary>
    /// <param name="payload">The JSON object.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <returns>The text, or <see langword="null"/> when there is no such property or it is not a text.</returns>
    public static string GetString(JsonObject payload, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var value = payload.FirstOrDefault(property => string.Equals(property.Key, propertyName, StringComparison.OrdinalIgnoreCase)).Value;

        return value is JsonValue text && text.TryGetValue<string>(out var result)
            ? result
            : null;
    }
}
