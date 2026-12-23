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

    /// <summary>
    /// Stops a record from using the secrets it names, because a change moves it to another server: a credential is only sent
    /// where it was entered for, and a secret is one. A secret the change names itself stays, since whoever made the change
    /// chose it for the new server.
    /// </summary>
    /// <param name="entity">The record, with the change merged into it.</param>
    /// <param name="data">The change, such as the entry of a recipe. An editor passes none, because it checks each secret itself.</param>
    /// <param name="isMoved">Tells whether a credential moves, or <see langword="null"/> when every one does.</param>
    /// <returns>The credentials left without a value, for a warning: the change neither names a secret for them nor brings one.</returns>
    public static IReadOnlyList<string> RemoveMovedSecretNames(this ExtensibleEntity entity, JsonNode data, Func<string, bool> isMoved = null)
    {
        ArgumentNullException.ThrowIfNull(entity);

        if (data is not JsonObject { Count: > 0 } json || !entity.TryGet<SecretReferences>(out var references))
        {
            return [];
        }

        var properties = Find(json, nameof(ExtensibleEntity.Properties)) as JsonObject;
        var removed = new List<string>();

        foreach (var (credential, secretName) in references.Names.ToArray())
        {
            if (NamesSecret(properties, credential, secretName) || isMoved?.Invoke(credential) == false)
            {
                continue;
            }

            entity.SetSecretName(credential, null);

            if (!string.IsNullOrWhiteSpace(secretName) && !BringsCredential(json, credential) && !BringsCredential(properties, credential))
            {
                removed.Add(credential);
            }
        }

        return removed;
    }

    /// <summary>
    /// Returns whether JSON holds a value for a credential, at the top or in a metadata object, as opposed to the name of a
    /// secret that does.
    /// </summary>
    /// <param name="json">The properties of a record, or a change of them.</param>
    /// <param name="credential">The name of the credential.</param>
    public static bool BringsCredential(JsonObject json, string credential)
        => json is not null &&
            (HasText(json, credential) ||
            json.Any(member => !string.Equals(member.Key, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase) && HasText(member.Value as JsonObject, credential)));

    /// <summary>
    /// Stops the properties of a record, given as JSON, from using a secret for a credential. The name is set to
    /// <see langword="null"/>, not left out, because leaving it out keeps the stored one when the change is merged.
    /// </summary>
    /// <param name="properties">The properties, changed in place.</param>
    /// <param name="credential">The name of the credential.</param>
    public static void ClearSecretName(JsonObject properties, string credential)
    {
        var names = GetNames(Find(properties, nameof(SecretReferences)));

        foreach (var name in names?.Select(member => member.Key).Where(name => string.Equals(name, credential, StringComparison.OrdinalIgnoreCase)).ToArray() ?? [])
        {
            names[name] = null;
        }
    }

    /// <summary>
    /// Keeps the secrets a stored record names in the properties that replace its own. A credential the properties name, or a
    /// member set to <see langword="null"/>, stays as given.
    /// </summary>
    /// <param name="properties">The properties that replace the stored ones, changed in place.</param>
    /// <param name="stored">The stored properties.</param>
    public static void KeepSecretNames(JsonObject properties, JsonObject stored)
    {
        ArgumentNullException.ThrowIfNull(properties);

        var storedNames = GetNames(Find(stored, nameof(SecretReferences)));

        if (storedNames is null)
        {
            return;
        }

        var key = properties.Select(member => member.Key).FirstOrDefault(name => string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase));

        if (key is null)
        {
            properties[nameof(SecretReferences)] = new JsonObject { [nameof(SecretReferences.Names)] = storedNames.DeepClone() };

            return;
        }

        if (GetNames(properties[key]) is not { } names)
        {
            return;
        }

        foreach (var (credential, secretName) in storedNames)
        {
            if (!names.Any(member => string.Equals(member.Key, credential, StringComparison.OrdinalIgnoreCase)))
            {
                names[credential] = secretName?.DeepClone();
            }
        }
    }

    /// <summary>
    /// Returns whether the properties a change brings name the secret a record uses now for a credential. A handler may read
    /// the names of the members more strictly than this class, so a name that was brought but not merged into the record
    /// doesn't count: the record still uses the secret it had before.
    /// </summary>
    /// <param name="properties">The properties the change brings, as JSON.</param>
    /// <param name="credential">The name of the credential.</param>
    /// <param name="secretName">The name of the secret in the record, with the change merged into it.</param>
    public static bool NamesSecret(JsonObject properties, string credential, string secretName)
        => (GetNames(Find(properties, nameof(SecretReferences))) ?? [])
            .Any(name => string.Equals(name.Key, credential, StringComparison.OrdinalIgnoreCase) &&
                name.Value is JsonValue value && value.TryGetValue<string>(out var given) && !string.IsNullOrWhiteSpace(given) &&
                string.Equals(given.Trim(), secretName?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Returns the name of the secret that the properties of a record, as JSON, give for a credential.
    /// </summary>
    /// <param name="properties">The properties, stored or brought by a recipe.</param>
    /// <param name="credential">The name of the credential.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    public static string GetSecretName(JsonObject properties, string credential)
        => Find(GetNames(Find(properties, nameof(SecretReferences))), credential) is JsonValue value && value.TryGetValue<string>(out var secretName)
            ? secretName
            : null;

    private static bool HasText(JsonObject json, string name)
        => Find(json, name) is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text);

    private static JsonObject GetNames(JsonNode references)
        => Find(references as JsonObject, nameof(SecretReferences.Names)) as JsonObject;

    private static JsonNode Find(JsonObject json, string name)
        => json?.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
