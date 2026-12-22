using System.Text.Json.Nodes;
using CrestApps.Core;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Reads and writes the <see cref="SecretReferences"/> of a record.
/// </summary>
public static class SecretReferencesExtensions
{
    /// <summary>
    /// Returns a credential of a record: its protected value together with the name of the secret the record references
    /// for it.
    /// </summary>
    /// <param name="entity">The record.</param>
    /// <param name="credential">The name of the credential, such as <c>ApiKey</c>.</param>
    /// <param name="protectedValue">The protected value the record's metadata holds, if any.</param>
    public static StoredSecret GetStoredSecret(this ExtensibleEntity entity, string credential, string protectedValue)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrEmpty(credential);

        return new StoredSecret(
            protectedValue,
            entity.TryGet<SecretReferences>(out var references) ? references.Names.GetValueOrDefault(credential) : null);
    }

    /// <summary>
    /// Sets the name of the secret a record references for a credential, or removes the reference.
    /// </summary>
    /// <param name="entity">The record.</param>
    /// <param name="credential">The name of the credential, such as <c>ApiKey</c>.</param>
    /// <param name="secretName">The name of the secret; empty to remove the reference.</param>
    public static void SetSecretName(this ExtensibleEntity entity, string credential, string secretName)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrEmpty(credential);

        var names = entity.TryGet<SecretReferences>(out var references)
            ? new Dictionary<string, string>(references.Names, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(secretName))
        {
            names.Remove(credential);
        }
        else
        {
            names[credential] = secretName;
        }

        if (names.Count == 0)
        {
            entity.Remove<SecretReferences>();

            return;
        }

        entity.Put(new SecretReferences { Names = names });
    }

    /// <summary>
    /// Applies the secret names that a recipe or an API call brings to the ones a record references. A name is added or
    /// replaces the one of the same credential, an empty one removes it, and the credentials the data leaves out keep theirs.
    /// </summary>
    /// <param name="entity">The record.</param>
    /// <param name="references">The <see cref="SecretReferences"/> of the data; <see langword="null"/> removes them all.</param>
    public static void MergeSecretReferences(this ExtensibleEntity entity, JsonNode references)
    {
        ArgumentNullException.ThrowIfNull(entity);

        if (references is null)
        {
            entity.Remove<SecretReferences>();

            return;
        }

        foreach (var (credential, secretName) in GetNames(references) ?? [])
        {
            if (!string.IsNullOrWhiteSpace(credential))
            {
                entity.SetSecretName(credential, secretName is JsonValue value && value.TryGetValue<string>(out var name) ? name : null);
            }
        }
    }

    /// <summary>
    /// Returns the names of the credentials for which the properties of a record, as JSON, name a secret.
    /// </summary>
    /// <param name="properties">The properties, stored or brought by a recipe.</param>
    public static IEnumerable<string> GetCredentialsInSecrets(JsonObject properties)
        => (GetNames(Find(properties, nameof(SecretReferences))) ?? [])
            .Where(name => name.Value is JsonValue value && value.TryGetValue<string>(out var secretName) && !string.IsNullOrWhiteSpace(secretName))
            .Select(name => name.Key);

    /// <summary>
    /// Returns whether a record references a secret that the stored record doesn't, which takes the permission to view
    /// secrets. Data that comes from a person, such as the body of an API call, is checked with it.
    /// </summary>
    /// <param name="entity">The record as it would be saved.</param>
    /// <param name="stored">The record as it is stored now; <see langword="null"/> for a new one.</param>
    public static bool ReferencesOtherSecretsThan(this ExtensibleEntity entity, ExtensibleEntity stored)
    {
        ArgumentNullException.ThrowIfNull(entity);

        return entity.TryGet<SecretReferences>(out var references) &&
            references.Names.Any(reference => !string.IsNullOrWhiteSpace(reference.Value) &&
                !string.Equals(reference.Value.Trim(), stored?.GetStoredSecret(reference.Key, protectedValue: null).SecretName, StringComparison.OrdinalIgnoreCase));
    }

    private static JsonObject GetNames(JsonNode references)
        => Find(references as JsonObject, nameof(SecretReferences.Names)) as JsonObject;

    private static JsonNode Find(JsonObject json, string name)
        => json?.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
