using System.Text.Json;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Finds a name an object of a JSON document gives twice, in the same or in different casing. Two readers of such an
/// object may each take another one of the values, so what is checked is not what is saved.
/// </summary>
public static class RepeatedJsonNames
{
    /// <summary>
    /// Finds the first name given twice in one object, at any depth.
    /// </summary>
    /// <param name="node">The JSON to search, before anything read its properties.</param>
    /// <returns>The name, or <see langword="null"/> when every object gives each name once.</returns>
    public static string Find(JsonNode node)
    {
        if (node is null)
        {
            return null;
        }

        // An object that gives a name twice throws when its properties are read as nodes, so its text is read instead.
        using var document = JsonDocument.Parse(node.ToJsonString());

        return Find(document.RootElement);
    }

    private static string Find(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().Select(Find).FirstOrDefault(repeated => repeated is not null);
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name))
            {
                return property.Name;
            }

            if (Find(property.Value) is { } repeated)
            {
                return repeated;
            }
        }

        return null;
    }
}
