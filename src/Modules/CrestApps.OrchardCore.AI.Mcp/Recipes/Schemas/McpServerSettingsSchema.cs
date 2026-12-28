using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.AI.Mcp.Recipes.Schemas;

/// <summary>
/// Describes the <c>McpServerSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
public sealed class McpServerSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc />
    public override string Name => nameof(McpServerSettings);

    /// <inheritdoc />
    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("How MCP clients sign in to the site's MCP server and which tools it exposes. Values in the shell configuration override these.")
            .Properties(
                (nameof(McpServerSettings.AuthenticationType), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Enum("OpenId", "ApiKey")
                    .Default("OpenId")
                    .Description("OpenId signs clients in with the site's OpenID server; ApiKey requires the API key below.")),
                (nameof(McpServerSettings.ApiKey), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The API key clients send when AuthenticationType is ApiKey. The site keeps only its SHA-256 hash: the import replaces the key with ApiKeyHash. A recipe should still not carry a production key: name a secret in 'ApiKeySecretName' instead.")),
                (nameof(McpServerSettings.ApiKeyHash), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String | SchemaValueType.Null)
                    .Description("The SHA-256 hash, in lowercase hexadecimal, of the API key. Set instead of ApiKey to keep the key itself out of the recipe.")),
                (nameof(McpServerSettings.ApiKeySecretName), SecretName("API key")),
                (nameof(McpServerSettings.RequireAccessPermission), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Default(true)
                    .Description("Whether OpenId clients also need the AccessMcpServer permission.")),
                (nameof(McpServerSettings.ExposeAllTools), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Default(false)
                    .Description("Whether every non-hidden tool and tool instance is exposed. When true, Tools is ignored.")),
                (nameof(McpServerSettings.Tools), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The names of the tools and tool instances exposed when ExposeAllTools is false.")),
                (nameof(McpServerSettings.KeyRoleName), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Description("The role a client that signs in with the settings key acts as. Leave it out for a visitor. The Administrator role and a role that holds the site owner permission are ignored.")),
                (nameof(McpServerSettings.ExposeAllPrompts), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Default(false)
                    .Description("Whether every prompt, including the ones added later, is exposed. When true, Prompts is ignored.")),
                (nameof(McpServerSettings.Prompts), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The names of the prompts exposed when ExposeAllPrompts is false. None by default.")),
                (nameof(McpServerSettings.ExposeAllResources), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Boolean)
                    .Default(false)
                    .Description("Whether every resource, including the ones added later, is exposed. When true, Resources is ignored.")),
                (nameof(McpServerSettings.Resources), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The ids of the resources exposed when ExposeAllResources is false. None by default.")),
                (nameof(McpServerSettings.AllowedHosts), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The host names the MCP server answers to besides loopback names, such as example.com or *.example.com. Once one is listed, other hosts are refused.")),
                (nameof(McpServerSettings.AllowedOrigins), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The origins a browser may call the MCP server from, such as https://app.example.com.")),
                (nameof(McpServerSettings.OpenIdAudience), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Description("Another audience an OpenID access token may carry. A token for the MCP server URL is accepted when the site's base URL or allowed hosts are set.")),
                (nameof(McpServerSettings.OpenIdScopes), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder().Type(SchemaValueType.String))
                    .Description("The scopes MCP clients ask for, published in the protected resource metadata.")),
                (nameof(McpServerSettings.OpenIdAuthorizationServer), new JsonSchemaBuilder()
                    .Type(SchemaValueType.String)
                    .Description("The issuer published in the protected resource metadata. Leave it out when this site issues the tokens.")))
            .AdditionalProperties(true);
}
