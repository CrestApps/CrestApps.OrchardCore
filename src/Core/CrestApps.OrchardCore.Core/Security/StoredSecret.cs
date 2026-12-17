using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Where a setting or a record keeps one credential: a value protected with the tenant's data protection keys, or the
/// name of a text secret of the Orchard Core Secrets module. The secret wins when both are set.
/// </summary>
/// <param name="ProtectedValue">The stored, protected value, if any.</param>
/// <param name="SecretName">The name of the referenced secret, if any.</param>
public readonly record struct StoredSecret(string ProtectedValue, string SecretName)
{
    /// <summary>
    /// Gets whether a credential is stored, either way.
    /// </summary>
    public bool IsSet
        => !string.IsNullOrWhiteSpace(ProtectedValue) || !string.IsNullOrWhiteSpace(SecretName);

    /// <summary>
    /// Creates the editor model the <c>&lt;secret-input&gt;</c> tag helper renders. It never holds the credential.
    /// </summary>
    public SecretInputViewModel ToInput()
        => SecretInputViewModel.Create(ProtectedValue, SecretName);
}
