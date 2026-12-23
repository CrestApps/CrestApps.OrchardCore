using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Removes the stored credentials of a record that data points at another server. A credential was entered for one server,
/// so data that names another one must bring its own.
/// </summary>
public static class RemoteConnectionCredentialGuard
{
    /// <summary>
    /// Removes from the stored properties the credentials that the next properties would send to another server, and from
    /// the record the names of the Orchard Core secrets that hold such credentials.
    /// </summary>
    /// <param name="entity">The stored record, which holds the names of its secrets.</param>
    /// <param name="source">The source of the record.</param>
    /// <param name="options">The descriptions of the credentials of this kind of record.</param>
    /// <param name="stored">The stored properties, changed in place. Names are found as the object finds them, so pass one that ignores case.</param>
    /// <param name="next">
    /// The properties as they will be, for the metadata objects that change. One that is cleared is there as <see langword="null"/>.
    /// </param>
    /// <returns>The names of the metadata objects and of the credentials removed for them.</returns>
    public static IReadOnlyList<(string MetadataName, string Credential)> RemoveOfAnotherServer(
        ExtensibleEntity entity,
        string source,
        RemoteConnectionCredentialOptions options,
        JsonObject stored,
        JsonObject next)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(next);

        var removed = new List<(string, string)>();
        var referenced = SecretReferencesExtensions.GetCredentialsInSecrets(stored).ToArray();

        foreach (var (name, value) in next)
        {
            if (IsReferences(name))
            {
                continue;
            }

            // The name of a secret can be stored without the settings it is for, and must not go to the first server named.
            var storedMetadata = stored[name] as JsonObject ?? [];

            // Data that clears the settings leaves the server too, or the next update could name another one unnoticed.
            var metadata = value as JsonObject ?? [];
            var before = storedMetadata.DeepClone().AsObject();

            foreach (var (holder, credential) in FindCredentials(storedMetadata))
            {
                if (!IsSameServer(options, name, before, metadata, credential))
                {
                    holder.Remove(credential);
                    removed.Add((name, credential));
                }
            }

            foreach (var credential in referenced.Where(credential => MayHold(options, source, name, credential)))
            {
                if (!IsSameServer(options, name, before, metadata, credential))
                {
                    entity.SetSecretName(credential, null);
                    removed.Add((name, credential));
                }
            }
        }

        return removed;
    }

    /// <summary>
    /// Finds every credential in a metadata object, at any depth, with the object that holds it.
    /// </summary>
    /// <param name="node">The metadata object.</param>
    public static IReadOnlyList<(JsonObject Holder, string Credential)> FindCredentials(JsonNode node)
    {
        var found = new List<(JsonObject, string)>();

        switch (node)
        {
            case JsonObject json:
                foreach (var (name, value) in json)
                {
                    if (IsCredential(name, value))
                    {
                        found.Add((json, name));
                    }
                    else
                    {
                        found.AddRange(FindCredentials(value));
                    }
                }

                break;
            case JsonArray array:
                found.AddRange(array.SelectMany(FindCredentials));

                break;
        }

        return found;
    }

    /// <summary>
    /// Determines whether a member holds a credential. A password of digits may be written as a number. A flag such as
    /// <c>ValidateAnyCertificate</c> is a setting.
    /// </summary>
    /// <param name="name">The name of the member.</param>
    /// <param name="value">The value of the member.</param>
    public static bool IsCredential(string name, JsonNode value)
        => IngestionSourceSecrets.IsSecret(name) && value?.GetValueKind() is JsonValueKind.String or JsonValueKind.Number;

    /// <summary>
    /// Determines whether metadata brings a credential that is not blank, at any depth.
    /// </summary>
    /// <param name="metadata">The metadata object data brings.</param>
    /// <param name="credential">The name of the credential.</param>
    public static bool Brings(JsonNode metadata, string credential)
        => FindCredentials(metadata).Any(found => string.Equals(found.Credential, credential, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(found.Holder[found.Credential].ToString()));

    /// <summary>
    /// Copies a JSON object so that its members are found ignoring case, at any depth. When a name is there in two cases, the
    /// last one counts, as it does when the settings are read.
    /// </summary>
    /// <param name="json">The JSON object.</param>
    public static JsonObject CopyIgnoringCase(JsonObject json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var copy = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });

        foreach (var (name, value) in json)
        {
            copy[name] = CopyNodeIgnoringCase(value);
        }

        return copy;
    }

    // The names of secrets don't say which settings they are for. Settings no enabled feature describes may hold any of them,
    // except one that belongs to the settings a feature describes for this source.
    private static bool MayHold(RemoteConnectionCredentialOptions options, string source, string metadataName, string credential)
        => options.Metadata.TryGetValue(metadataName, out var credentials)
            ? credentials.MemberNames.Contains(credential)
            : !options.Metadata.Values.Any(described => string.Equals(described.Source, source, StringComparison.OrdinalIgnoreCase) && described.MemberNames.Contains(credential));

    private static bool IsSameServer(RemoteConnectionCredentialOptions options, string metadataName, JsonObject stored, JsonObject next, string credential)
    {
        if (options.Metadata.TryGetValue(metadataName, out var credentials))
        {
            return credentials.IsSameServer(stored, next, credential);
        }

        // The feature that knows which members are the address is off, so any other setting may be part of it.
        return JsonNode.DeepEquals(WithoutCredentials(stored), WithoutCredentials(next));
    }

    private static JsonObject WithoutCredentials(JsonObject metadata)
    {
        var copy = metadata.DeepClone().AsObject();

        foreach (var (holder, credential) in FindCredentials(copy))
        {
            holder.Remove(credential);
        }

        return copy;
    }

    private static JsonNode CopyNodeIgnoringCase(JsonNode node)
        => node switch
        {
            JsonObject json => CopyIgnoringCase(json),
            JsonArray array => new JsonArray([.. array.Select(CopyNodeIgnoringCase)]),
            _ => node?.DeepClone(),
        };

    private static bool IsReferences(string name)
        => string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase);
}
