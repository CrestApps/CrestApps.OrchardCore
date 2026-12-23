namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// The names of the Orchard Core secrets a record uses, by the name of the credential each one holds. It is kept in the
/// record's properties, next to the metadata that holds the protected values, for the metadata types CrestApps.Core
/// owns: they have no member for the name of a secret. A type this solution owns has a <c>{Credential}SecretName</c>
/// member instead.
/// </summary>
public sealed class SecretReferences
{
    /// <summary>
    /// Gets or sets the secret names by credential, such as <c>ApiKey</c>. The names of the credentials ignore case, also
    /// when they were read from JSON, which a recipe or an API call may have written in another case.
    /// </summary>
    public Dictionary<string, string> Names
    {
        get;
        set
        {
            field = new(StringComparer.OrdinalIgnoreCase);

            foreach (var (credential, secretName) in value ?? [])
            {
                field[credential] = secretName;
            }
        }
    } = new(StringComparer.OrdinalIgnoreCase);
}
