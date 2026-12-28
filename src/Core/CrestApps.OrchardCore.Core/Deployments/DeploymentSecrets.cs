using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Core.Deployments;

/// <summary>
/// Keeps secrets out of deployment plans and recipes.
/// </summary>
public static class DeploymentSecrets
{
    /// <summary>
    /// Blanks the values of a map of names and values, such as HTTP headers or environment variables, and keeps the names,
    /// so whoever imports it sees which values to enter. Any of them may hold a token, whatever its name.
    /// </summary>
    /// <param name="node">The exported object that holds the map.</param>
    /// <param name="propertyName">The name of the map.</param>
    public static void BlankValues(JsonObject node, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentException.ThrowIfNullOrEmpty(propertyName);

        if (node[propertyName] is not JsonObject values)
        {
            return;
        }

        foreach (var name in values.Select(value => value.Key).ToArray())
        {
            values[name] = string.Empty;
        }
    }
}
