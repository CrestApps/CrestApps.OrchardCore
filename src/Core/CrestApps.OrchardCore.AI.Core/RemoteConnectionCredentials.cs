using System.Globalization;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Describes the credentials in one metadata object of a record that connects to a remote server, such as an MCP resource
/// or a file source: which server each credential is for, and how the feature reads it back.
/// </summary>
public sealed class RemoteConnectionCredentials
{
    private readonly Func<JsonObject, JsonObject, string, bool> _isSameServer;

    /// <summary>
    /// Initializes a new instance of the <see cref="RemoteConnectionCredentials"/> class.
    /// </summary>
    /// <param name="source">The source of the records that use the metadata object, such as the resource type <c>ftp</c> or the connector <c>Ftp</c>.</param>
    /// <param name="metadataType">The type of the metadata object, such as <c>FtpConnectionMetadata</c>.</param>
    /// <param name="hostName">
    /// The name of the member that holds the host. An import without it changes only the settings it brings.
    /// </param>
    /// <param name="dataProtectionPurpose">The purpose the feature reads the credentials back with.</param>
    /// <param name="isSameServer">
    /// Returns whether the credential with the given name is sent to the same server by the stored metadata object and by the
    /// one that replaces it. When it is not, the stored credential is not kept.
    /// </param>
    public RemoteConnectionCredentials(string source, Type metadataType, string hostName, string dataProtectionPurpose, Func<JsonObject, JsonObject, string, bool> isSameServer)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentNullException.ThrowIfNull(metadataType);
        ArgumentException.ThrowIfNullOrEmpty(hostName);
        ArgumentException.ThrowIfNullOrEmpty(dataProtectionPurpose);
        ArgumentNullException.ThrowIfNull(isSameServer);

        Source = source;
        MetadataName = metadataType.Name;
        MemberNames = metadataType.GetProperties().Select(property => property.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HostName = hostName;
        DataProtectionPurpose = dataProtectionPurpose;
        _isSameServer = isSameServer;
    }

    /// <summary>
    /// Gets the source of the records that use the metadata object.
    /// </summary>
    public string Source { get; }

    /// <summary>
    /// Gets the name of the metadata object in the properties of a record.
    /// </summary>
    public string MetadataName { get; }

    /// <summary>
    /// Gets the names of the members of the metadata object, found ignoring case.
    /// </summary>
    public IReadOnlySet<string> MemberNames { get; }

    /// <summary>
    /// Gets the name of the member that holds the host.
    /// </summary>
    public string HostName { get; }

    /// <summary>
    /// Gets the purpose the feature reads the credentials back with.
    /// </summary>
    public string DataProtectionPurpose { get; }

    /// <summary>
    /// Determines whether a credential is sent to the same server by both metadata objects.
    /// </summary>
    /// <param name="stored">The stored metadata object.</param>
    /// <param name="incoming">The metadata object that replaces it.</param>
    /// <param name="credential">The name of the credential, such as <c>Password</c>.</param>
    /// <returns><see langword="true"/> when the server is the same.</returns>
    public bool IsSameServer(JsonObject stored, JsonObject incoming, string credential)
        => _isSameServer(stored, incoming, credential);

    /// <summary>
    /// Determines whether two metadata objects hold the same host and port.
    /// </summary>
    /// <param name="stored">The stored metadata object.</param>
    /// <param name="incoming">The metadata object that replaces it.</param>
    /// <param name="hostName">The name of the member that holds the host.</param>
    /// <param name="portName">The name of the member that holds the port.</param>
    /// <param name="defaultPort">The port used when none is set.</param>
    /// <returns><see langword="true"/> when the host and the port are the same.</returns>
    public static bool IsSameAddress(JsonObject stored, JsonObject incoming, string hostName, string portName, int? defaultPort)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(incoming);

        return string.Equals(GetText(stored, hostName), GetText(incoming, hostName), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(GetPort(stored), GetPort(incoming), StringComparison.Ordinal);

        string GetPort(JsonObject metadata)
            => GetText(metadata, portName) ?? defaultPort?.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Returns the trimmed text of a member, or <see langword="null"/> when it is missing or blank.
    /// </summary>
    /// <param name="metadata">The metadata object.</param>
    /// <param name="name">The name of the member.</param>
    public static string GetText(JsonObject metadata, string name)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        var text = metadata[name]?.ToString().Trim();

        return string.IsNullOrEmpty(text) ? null : text;
    }
}
