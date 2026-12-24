using CrestApps.OrchardCore.AI.Core;

namespace CrestApps.OrchardCore.AI.Mcp.Core;

/// <summary>
/// How the credentials of MCP resources are kept when a recipe or a deployment imports them. A feature whose resource type
/// stores credentials describes them here; a credential of a metadata object that is not described is not stored.
/// </summary>
public sealed class McpResourceSecretOptions : RemoteConnectionCredentialOptions
{
}
