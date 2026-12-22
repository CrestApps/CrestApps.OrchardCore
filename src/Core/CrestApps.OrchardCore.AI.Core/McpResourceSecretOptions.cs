namespace CrestApps.OrchardCore.AI.Mcp.Core;

/// <summary>
/// How the credentials of MCP resources are protected when a recipe or a deployment imports them. A credential is a member
/// of a metadata object that is named like one, such as a password or a private key. A feature whose resource type stores
/// credentials adds the purpose it reads them back with; a credential of a metadata object without a purpose is not stored.
/// </summary>
public sealed class McpResourceSecretOptions
{
    /// <summary>
    /// Gets the data protection purposes by the name of the metadata object in the properties of a resource, such as
    /// <c>FtpConnectionMetadata</c>.
    /// </summary>
    public IDictionary<string, string> DataProtectionPurposes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
