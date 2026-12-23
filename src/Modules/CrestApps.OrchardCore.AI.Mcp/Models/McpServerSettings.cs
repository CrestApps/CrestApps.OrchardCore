using CrestApps.Core.AI.Mcp.Models;

namespace CrestApps.OrchardCore.AI.Mcp.Models;

/// <summary>
/// The site settings that configure the MCP server feature. The values are loaded into
/// <see cref="McpServerOptions"/> by <see cref="Services.McpServerOptionsConfiguration"/>, so an operator can
/// configure authentication and control which tools are exposed to MCP clients from the admin UI. The API key is kept
/// only as its hash, in <see cref="ApiKeyHash"/>, or in the Orchard Core secret named by <see cref="ApiKeySecretName"/>.
/// </summary>
public sealed class McpServerSettings
{
    /// <summary>
    /// The data protection purpose of the API key. The site keeps only the hash of a key entered in the settings; an earlier
    /// version stored it protected for this purpose.
    /// </summary>
    internal const string ProtectionPurpose = "CrestApps.OrchardCore.AI.Mcp.ServerApiKey";

    /// <summary>
    /// Gets or sets the authentication type used by the MCP server.
    /// </summary>
    public McpServerAuthenticationType AuthenticationType { get; set; } = McpServerAuthenticationType.OpenId;

    /// <summary>
    /// Gets or sets an API key given in plain text, by a recipe or by an older version that stored the key as given. It is
    /// never kept: the recipe import, the editor and a migration replace it with its <see cref="ApiKeyHash"/>.
    /// </summary>
    public string ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 hash, in hexadecimal, of the API key required when <see cref="AuthenticationType"/> is
    /// <see cref="McpServerAuthenticationType.ApiKey"/>.
    /// </summary>
    public string ApiKeyHash { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the API key. It wins over <see cref="ApiKeyHash"/>.
    /// </summary>
    public string ApiKeySecretName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the <c>AccessMcpServer</c> permission is required. Applies
    /// only when <see cref="AuthenticationType"/> is <see cref="McpServerAuthenticationType.OpenId"/>.
    /// </summary>
    public bool RequireAccessPermission { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether every non-hidden tool and configured tool instance is exposed
    /// to MCP clients. When <c>false</c> (the default), only the tools listed in <see cref="Tools"/> are
    /// exposed. When <c>true</c>, <see cref="Tools"/> is ignored and everything is exposed.
    /// </summary>
    public bool ExposeAllTools { get; set; }

    /// <summary>
    /// Gets or sets the allow-list of tool names and tool instance names exposed to MCP clients when
    /// <see cref="ExposeAllTools"/> is <c>false</c>.
    /// </summary>
    public IList<string> Tools { get; set; } = [];

    /// <summary>
    /// Gets or sets the role the settings key acts as, or <see langword="null"/> for a visitor, the default.
    /// </summary>
    public string KeyRoleName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether every prompt is exposed to MCP clients. Off by default.
    /// </summary>
    public bool ExposeAllPrompts { get; set; }

    /// <summary>
    /// Gets or sets the names of the prompts exposed when <see cref="ExposeAllPrompts"/> is off. None by default.
    /// </summary>
    public IList<string> Prompts { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether every resource is exposed to MCP clients. Off by default.
    /// </summary>
    public bool ExposeAllResources { get; set; }

    /// <summary>
    /// Gets or sets the ids of the resources exposed when <see cref="ExposeAllResources"/> is off. None by default.
    /// </summary>
    public IList<string> Resources { get; set; } = [];

    /// <summary>
    /// Gets or sets the host names the MCP server answers to, besides loopback names. Once one is listed, a request
    /// under another host is refused, which stops DNS rebinding.
    /// </summary>
    public IList<string> AllowedHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets the origins a browser may call the MCP server from. A request from any other origin is refused; a
    /// client that is not a browser sends no origin and is let through.
    /// </summary>
    public IList<string> AllowedOrigins { get; set; } = [];

    /// <summary>
    /// Gets or sets another audience an OpenID access token may carry to be used on the MCP server (RFC 8707). A token
    /// issued for the MCP server's own URL, such as <c>https://example.com/mcp</c>, is always accepted when that URL is
    /// known: the site's base URL is set, or allowed hosts limit the host a request may name.
    /// </summary>
    public string OpenIdAudience { get; set; }

    /// <summary>
    /// Gets or sets the scopes MCP clients ask for, published as <c>scopes_supported</c> in the protected resource
    /// metadata (RFC 9728).
    /// </summary>
    public IList<string> OpenIdScopes { get; set; } = [];

    /// <summary>
    /// Gets or sets the issuer of the authorization server that issues tokens for the MCP server, published in its
    /// protected resource metadata (RFC 9728). Empty means this site.
    /// </summary>
    public string OpenIdAuthorizationServer { get; set; }
}
