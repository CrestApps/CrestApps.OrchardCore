namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The descriptions of the credentials that one kind of record stores to connect to remote servers. A credential is a
/// member of a metadata object that is named like one, such as a password or a private key.
/// </summary>
public abstract class RemoteConnectionCredentialOptions
{
    /// <summary>
    /// Gets the descriptions by the name of the metadata object in the properties of a record, such as
    /// <c>FtpConnectionMetadata</c>.
    /// </summary>
    public IDictionary<string, RemoteConnectionCredentials> Metadata { get; } = new Dictionary<string, RemoteConnectionCredentials>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Adds the description of a metadata object, or replaces the one it has.
    /// </summary>
    /// <param name="credentials">The description.</param>
    public void Add(RemoteConnectionCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        Metadata[credentials.MetadataName] = credentials;
    }
}
