namespace CrestApps.OrchardCore.AI.Mcp.Core;

/// <summary>
/// How the credentials of MCP resources are kept when a recipe or a deployment imports them. A credential is a member of a
/// metadata object that is named like one, such as a password or a private key. A feature whose resource type stores
/// credentials describes them here; a credential of a metadata object that is not described is not stored.
/// </summary>
public sealed class McpResourceSecretOptions
{
    /// <summary>
    /// Gets the descriptions by the name of the metadata object in the properties of a resource, such as
    /// <c>FtpConnectionMetadata</c>.
    /// </summary>
    public IDictionary<string, McpResourceCredentials> Metadata { get; } = new Dictionary<string, McpResourceCredentials>(StringComparer.OrdinalIgnoreCase);
}
