using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// What a deployment, a provider connection or a tool instance does, to tell whether a person changes it and to find the
/// work that uses it (<see cref="AIServiceIdentityRecordLock"/>). Two records are equal when they do the same.
/// </summary>
/// <param name="Kind">The kind of record.</param>
/// <param name="ItemId">The record's identifier.</param>
/// <param name="Name">The record's technical name.</param>
/// <param name="State">What the record does, without its owner and its dates.</param>
public sealed record AIServiceIdentityRecord(AIServiceIdentityRecordKind Kind, string ItemId, string Name, string State)
{
    /// <summary>
    /// Reads a deployment. Its price is left out, because it changes nothing the deployment does.
    /// </summary>
    /// <param name="deployment">The deployment.</param>
    /// <returns>What it does now.</returns>
    public static AIServiceIdentityRecord From(AIDeployment deployment)
    {
        ArgumentNullException.ThrowIfNull(deployment);

        return new(AIServiceIdentityRecordKind.Deployment, deployment.ItemId, deployment.Name, GetState([deployment.ModelName, deployment.ClientName, deployment.ConnectionName], deployment.Properties, nameof(AIDeploymentPricing)));
    }

    /// <summary>
    /// Reads a provider connection. Its title is left out.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <returns>What it does now.</returns>
    public static AIServiceIdentityRecord From(AIProviderConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        return new(AIServiceIdentityRecordKind.Connection, connection.ItemId, connection.Name, GetState([connection.ClientName], connection.Properties));
    }

    /// <summary>
    /// Reads a tool instance. Its description counts, because the model reads it.
    /// </summary>
    /// <param name="instance">The tool instance.</param>
    /// <returns>What it does now.</returns>
    public static AIServiceIdentityRecord From(AIToolInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        return new(AIServiceIdentityRecordKind.ToolInstance, instance.ItemId, instance.Name, GetState([instance.Source, instance.Description], instance.Properties));
    }

    /// <summary>
    /// Whether a selector, a name or an identifier, means this record.
    /// </summary>
    /// <param name="selector">The selector.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool IsNamed(string selector)
        => !string.IsNullOrWhiteSpace(selector) &&
            (string.Equals(selector.Trim(), Name?.Trim(), StringComparison.OrdinalIgnoreCase) || string.Equals(selector.Trim(), ItemId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether one of a set of selectors means this record.
    /// </summary>
    /// <param name="selectors">The selectors.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    public bool IsIn(IEnumerable<string> selectors)
        => selectors?.Any(IsNamed) == true;

    // An editor writes back every value it knows, so a value that is empty, false or zero reads the same as none.
    private static string GetState(string[] values, IDictionary<string, object> properties, string ignoredProperty = null)
    {
        var node = JsonSerializer.SerializeToNode(properties ?? new Dictionary<string, object>(), ExtensibleEntityExtensions.JsonSerializerOptions) as JsonObject ?? [];

        foreach (var key in node.Select(property => property.Key).Where(key => string.Equals(key, ignoredProperty, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            node.Remove(key);
        }

        return JsonSerializer.Serialize(values.Select(value => string.IsNullOrWhiteSpace(value) ? null : value.Trim())) + AIServiceIdentityWork.Canonical(node, dropEmpty: true).ToJsonString();
    }
}
