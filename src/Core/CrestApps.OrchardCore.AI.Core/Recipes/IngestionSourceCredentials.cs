using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.Recipes;

/// <summary>
/// Keeps the stored credentials of an ingestion source, such as a file source's FTP password, on the server they were
/// entered for. A catalog manager merges the data of a recipe or an API call into the stored settings, so without this
/// check, data that names another server would have the stored password sent there.
/// </summary>
public static class IngestionSourceCredentials
{
    /// <summary>
    /// Removes from an ingestion source the stored credentials, and the names of the secrets that hold one, that the data
    /// would send to another server. Call it before the data is applied: what the data brings itself is applied afterwards.
    /// </summary>
    /// <param name="source">The stored ingestion source.</param>
    /// <param name="data">The data that will be applied to it, with its <c>Source</c> and <c>Properties</c>.</param>
    /// <param name="options">The descriptions of the credentials.</param>
    /// <returns>The names of the credentials removed that the data does not bring again.</returns>
    public static IReadOnlyCollection<string> RemoveOfAnotherServer(IngestionSource source, JsonObject data, IngestionSourceSecretOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var brought = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // A secret is found by the name of its credential, whatever the connector, so one named for an FTP server would be
        // used for the SFTP server that another connector reads its settings for.
        if (Find(data, nameof(IngestionSource.Source)).Any(kind => kind is not null && !string.Equals(kind.ToString().Trim(), source.Source, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var credential in SecretReferencesExtensions.GetCredentialsInSecrets(Serialize(source)).ToArray())
            {
                source.SetSecretName(credential, null);
                removed.Add(credential);
            }
        }

        // Whichever of two that differ in letter case is applied, the credentials don't leave their server.
        foreach (var properties in Find(data, nameof(IngestionSource.Properties)).OfType<JsonObject>())
        {
            var stored = RemoteConnectionCredentialGuard.CopyIgnoringCase(Serialize(source));

            // Merged as the manager does, and only then made to ignore case: the settings the data adds are read that way too.
            var next = RemoteConnectionCredentialGuard.CopyIgnoringCase(
                AISourceCatalogApi.Merge(RemoteConnectionCredentialGuard.CopyIgnoringCase(stored), properties));

            foreach (var (metadataName, credential) in RemoteConnectionCredentialGuard.RemoveOfAnotherServer(source, source.Source, options, stored, next))
            {
                removed.Add(credential);

                if (source.Properties.ContainsKey(metadataName) && stored[metadataName] is JsonObject metadata)
                {
                    source.Properties[metadataName] = metadata.DeepClone();
                }
            }

            brought.UnionWith(SecretReferencesExtensions.GetCredentialsInSecrets(properties));
            brought.UnionWith(removed.Where(credential => RemoteConnectionCredentialGuard.Brings(properties, credential)));
        }

        removed.ExceptWith(brought);

        return removed;
    }

    /// <summary>
    /// Logs a warning for each credential that <see cref="RemoveOfAnotherServer"/> removed, so an administrator can tell why
    /// the source no longer signs in.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="source">The ingestion source the credentials were stored for.</param>
    /// <param name="credentials">The names of the credentials removed.</param>
    public static void LogRemoved(ILogger logger, IngestionSource source, IEnumerable<string> credentials)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(credentials);

        foreach (var credential in credentials)
        {
            logger.LogWarning(
                "The stored credential '{Credential}' of the source '{SourceId}' was removed, because an import or an API call changed the server it was entered for. Enter it again.",
                credential.SanitizeLogValue(),
                source.ItemId.SanitizeLogValue());
        }
    }

    /// <summary>
    /// Finds the members of a JSON object with a name, ignoring case.
    /// </summary>
    internal static IEnumerable<JsonNode> Find(JsonObject json, string name)
        => (json ?? []).Where(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)).Select(member => member.Value);

    /// <summary>
    /// Reads the stored properties of an ingestion source as JSON.
    /// </summary>
    internal static JsonObject Serialize(IngestionSource source)
        => JsonSerializer.SerializeToNode(source.Properties, ExtensibleEntityExtensions.JsonSerializerOptions) as JsonObject ?? [];
}
