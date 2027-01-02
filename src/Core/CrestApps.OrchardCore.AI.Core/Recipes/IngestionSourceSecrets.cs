using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Core.Recipes;

/// <summary>
/// Finds the secrets in the extension data of an ingestion source, such as a file source's FTP password or a crawler's
/// access token, so a deployment plan never carries them and a recipe that leaves them out keeps the stored ones.
/// </summary>
/// <remarks>
/// A member is a secret when it holds text and its name ends with one of <see cref="SecretSuffixes"/>, ignoring case,
/// wherever it sits in the extension data. Matching by name keeps connection metadata added by other modules covered without listing it.
/// Secrets are protected with the keys of the site that stored them, so they could not be read on another site anyway.
/// </remarks>
public static class IngestionSourceSecrets
{
    /// <summary>
    /// The endings of the member names that hold a secret.
    /// </summary>
    public static readonly IReadOnlyList<string> SecretSuffixes =
    [
        "Password",
        "Passphrase",
        "PrivateKey",
        "Secret",
        "ApiKey",
        "AccessKey",
        "Token",
        "Certificate",
        "ConnectionString",
    ];

    /// <summary>
    /// Determines whether a member name holds a secret.
    /// </summary>
    /// <param name="name">The member name.</param>
    /// <returns><see langword="true"/> when the member holds a secret.</returns>
    public static bool IsSecret(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var suffix in SecretSuffixes)
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Removes every secret member from a JSON tree, at any depth.
    /// </summary>
    /// <param name="node">The JSON to clean, changed in place.</param>
    public static void Remove(JsonNode node)
    {
        switch (node)
        {
            case JsonObject json:
                // The site's configuration reads a key of digits as a number.
                foreach (var name in json.Where(member => IsSecretValue(member.Key, member.Value) || (IsSecret(member.Key) && member.Value?.GetValueKind() == JsonValueKind.Number)).Select(member => member.Key).ToArray())
                {
                    json.Remove(name);
                }

                foreach (var (name, value) in json)
                {
                    // The names of Orchard Core secrets are kept under the names of the credentials, and are not secret.
                    if (!string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
                    {
                        Remove(value);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Remove(item);
                }

                break;
        }
    }

    /// <summary>
    /// Removes the secrets an incoming JSON tree gives as text that is already protected. Whoever has such text, such as
    /// from an old export, may not know the secret, and could have it sent to a server of their own.
    /// </summary>
    /// <param name="node">The incoming JSON, changed in place.</param>
    /// <returns>The paths of the removed secrets, such as <c>AzureAISearchSourceMetadata.ApiKey</c>.</returns>
    public static IReadOnlyList<string> RemoveProtected(JsonNode node)
    {
        var removed = new List<string>();

        RemoveProtected(node, path: string.Empty, removed);

        return removed;
    }

    private static void RemoveProtected(JsonNode node, string path, List<string> removed)
    {
        switch (node)
        {
            case JsonObject json:
                foreach (var (name, value) in json.ToArray())
                {
                    // The names of Orchard Core secrets are kept under the names of the credentials, and are not secret.
                    if (string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (IsSecretValue(name, value) && ProtectedSettingExtensions.IsProtectedSetting(value.GetValue<string>()))
                    {
                        json.Remove(name);
                        removed.Add(path + name);

                        continue;
                    }

                    RemoveProtected(value, $"{path}{name}.", removed);
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    RemoveProtected(item, path, removed);
                }

                break;
        }
    }

    /// <summary>
    /// Copies into an incoming JSON tree the stored secrets it leaves out or leaves blank, at any depth, so updating a
    /// record from a recipe that carries no secret keeps the one it has.
    /// </summary>
    /// <remarks>
    /// A credential that an Orchard Core secret holds, for the stored record or for the incoming data, is left alone. Its
    /// stored value was replaced by the secret, and copied into the data it would look like a new one the recipe brings.
    /// </remarks>
    /// <param name="incoming">The JSON the recipe carries, changed in place.</param>
    /// <param name="stored">The JSON of the stored record.</param>
    public static void KeepStored(JsonObject incoming, JsonObject stored)
    {
        ArgumentNullException.ThrowIfNull(incoming);

        if (stored is null)
        {
            return;
        }

        var inSecrets = SecretReferencesExtensions.GetCredentialsInSecrets(stored)
            .Concat(SecretReferencesExtensions.GetCredentialsInSecrets(incoming))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        KeepStored(incoming, stored, inSecrets);
    }

    private static void KeepStored(JsonObject incoming, JsonObject stored, HashSet<string> inSecrets)
    {
        foreach (var (name, value) in stored)
        {
            // The names of secrets sit under the names of their credentials, and are not values to keep.
            if (string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (IsSecretValue(name, value))
            {
                if (inSecrets.Contains(name))
                {
                    continue;
                }

                if (incoming[name] is null || (incoming[name] is JsonValue text && text.TryGetValue<string>(out var current) && string.IsNullOrWhiteSpace(current)))
                {
                    incoming[name] = value?.DeepClone();
                }

                continue;
            }

            if (value is JsonObject child && incoming[name] is JsonObject incomingChild)
            {
                KeepStored(incomingChild, child, inSecrets);
            }
        }
    }

    /// <summary>
    /// Determines whether a member holds a secret. A secret is text: a flag such as <c>ValidateAnyCertificate</c> ends like
    /// a secret but is a setting.
    /// </summary>
    /// <param name="name">The member name.</param>
    /// <param name="value">The member's value.</param>
    /// <returns><see langword="true"/> when the member holds a secret.</returns>
    public static bool IsSecretValue(string name, JsonNode value)
        => IsSecret(name) && value is JsonValue text && text.GetValueKind() == JsonValueKind.String;
}
