using CrestApps.Core;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// How the secrets in the metadata of a record are protected when a recipe, a deployment import or an API call brings
/// them. A feature whose metadata holds a secret adds the purpose it reads the secret back with; a secret of a metadata
/// object without a purpose is not stored.
/// </summary>
/// <typeparam name="T">The record type.</typeparam>
public sealed class ImportedSecretOptions<T>
    where T : ExtensibleEntity
{
    /// <summary>
    /// Gets the data protection purposes by the name of the metadata object in the properties of a record, such as
    /// <c>FtpConnectionMetadata</c>.
    /// </summary>
    public IDictionary<string, string> DataProtectionPurposes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
