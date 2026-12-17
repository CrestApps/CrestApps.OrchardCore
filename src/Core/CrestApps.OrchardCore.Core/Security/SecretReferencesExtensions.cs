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
            entity.TryGet<SecretReferences>(out var references) ? references.Names?.GetValueOrDefault(credential) : null);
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

        var names = entity.TryGet<SecretReferences>(out var references) && references.Names is not null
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
}
