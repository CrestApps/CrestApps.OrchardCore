using System.Globalization;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Mcp.Core;

/// <summary>
/// Describes the credentials in one metadata object of an MCP resource.
/// </summary>
public sealed class McpResourceCredentials
{
    private readonly Func<JsonObject, JsonObject, string, bool> _isSameServer;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpResourceCredentials"/> class.
    /// </summary>
    /// <param name="resourceType">The type of the resources that use the metadata object, which is their source, such as <c>ftp</c>.</param>
    /// <param name="metadataType">The type of the metadata object, such as <c>FtpConnectionMetadata</c>.</param>
    /// <param name="hostName">
    /// The name of the member that holds the host. An import without it changes only the settings it brings.
    /// </param>
    /// <param name="dataProtectionPurpose">The purpose the feature reads the credentials back with.</param>
    /// <param name="isSameServer">
    /// Returns whether the credential with the given name is sent to the same server by the stored metadata object and by the
    /// one an import brings. When it is not, the stored credential is not kept.
    /// </param>
    public McpResourceCredentials(string resourceType, Type metadataType, string hostName, string dataProtectionPurpose, Func<JsonObject, JsonObject, string, bool> isSameServer)
    {
        ArgumentException.ThrowIfNullOrEmpty(resourceType);
        ArgumentNullException.ThrowIfNull(metadataType);
        ArgumentException.ThrowIfNullOrEmpty(hostName);
        ArgumentException.ThrowIfNullOrEmpty(dataProtectionPurpose);
        ArgumentNullException.ThrowIfNull(isSameServer);

        ResourceType = resourceType;
        MetadataName = metadataType.Name;
        MemberNames = metadataType.GetProperties().Select(property => property.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HostName = hostName;
        DataProtectionPurpose = dataProtectionPurpose;
        _isSameServer = isSameServer;
    }

    /// <summary>
    /// Gets the type of the resources that use the metadata object.
    /// </summary>
    public string ResourceType { get; }

    /// <summary>
    /// Gets the name of the metadata object in the properties of a resource.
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
    /// <param name="incoming">The metadata object an import brings.</param>
    /// <param name="credential">The name of the credential, such as <c>Password</c>.</param>
    /// <returns><see langword="true"/> when the server is the same.</returns>
    public bool IsSameServer(JsonObject stored, JsonObject incoming, string credential)
        => _isSameServer(stored, incoming, credential);

    /// <summary>
    /// Determines whether two metadata objects hold the same host and port.
    /// </summary>
    /// <param name="stored">The stored metadata object.</param>
    /// <param name="incoming">The metadata object an import brings.</param>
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
