using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Reads the settings of a provider from the data of an AI provider connection, such as the entry of a recipe.
/// </summary>
public static class AIProviderConnectionData
{
    /// <summary>
    /// Gets the settings of a provider: the ones at the top of the data, replaced by the ones under
    /// <see cref="AIProviderConnection.Properties"/>. Names are found in any letter case, as the store finds them when it
    /// reads the connection again, so a key is protected whichever way its name is written. The properties themselves are
    /// the ones <see cref="AIProviderConnectionHandler"/> merges into the connection, whose name it matches exactly.
    /// </summary>
    /// <param name="data">The data.</param>
    /// <param name="members">The names of the settings.</param>
    /// <param name="metadataNames">The names the settings may have under the properties; the first one found is used.</param>
    /// <returns>The settings, found in any letter case, or <see langword="null"/> when the data brings none.</returns>
    public static JsonObject GetMetadata(JsonNode data, IEnumerable<string> members, params string[] metadataNames)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(metadataNames);

        var result = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });

        foreach (var member in members)
        {
            if (Find(data, member) is { } value)
            {
                result[member] = value.DeepClone();
            }
        }

        var properties = (data as JsonObject)?[nameof(AIProviderConnection.Properties)];
        var metadata = metadataNames.Select(name => Find(properties, name)).FirstOrDefault(node => node is not null);

        foreach (var (name, value) in metadata?.AsObject() ?? [])
        {
            result[name] = value?.DeepClone();
        }

        return result.Count == 0 ? null : result;
    }

    // Of two names that differ only in letter case the last one wins, as it does when the connection is read.
    private static JsonNode Find(JsonNode node, string name)
        => (node as JsonObject)?.LastOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
