using System.Text.Json.Serialization;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Endpoints;

/// <summary>
/// Publishes the protected resource metadata of the MCP server (RFC 9728) in OpenID mode, so an MCP client learns which
/// authorization server issues tokens for it and which audience the token must carry. In the other modes there is none.
/// </summary>
internal static class McpProtectedResourceMetadataEndpoint
{
    public static IEndpointRouteBuilder MapMcpProtectedResourceMetadata(this IEndpointRouteBuilder builder)
    {
        builder.MapGet(McpProtectedResource.MetadataPath, HandleAsync).AllowAnonymous();

        return builder;
    }

    internal static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        IOptionsMonitor<McpServerOptions> options,
        ISiteService siteService)
    {
        if (options.CurrentValue.AuthenticationType != McpServerAuthenticationType.OpenId)
        {
            return TypedResults.NotFound();
        }

        var site = await siteService.GetSiteSettingsAsync();
        var settings = site.GetOrCreate<McpServerSettings>();
        var authorizationServer = McpProtectedResource.GetAuthorizationServer(site.BaseUrl, settings, httpContext.Request);
        var scopes = McpProtectedResource.GetScopes(settings);

        // The resource is the URL clients call (RFC 9728 section 3.3), so it comes only from the site's base URL or a
        // request whose host the allowed hosts limit. Without it, a client could be told any host.
        var resource = McpProtectedResource.GetResourceUrl(site.BaseUrl, settings, httpContext.Request);

        if (resource is null || authorizationServer is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Json(new ProtectedResourceMetadata
        {
            Resource = resource,
            AuthorizationServers = [authorizationServer],
            ScopesSupported = scopes.Length == 0 ? null : scopes,
            BearerMethodsSupported = ["header"],
            ResourceName = "Orchard Core MCP Server",
        });
    }

    internal sealed class ProtectedResourceMetadata
    {
        [JsonPropertyName("resource")]
        public string Resource { get; init; }

        [JsonPropertyName("authorization_servers")]
        public string[] AuthorizationServers { get; init; }

        [JsonPropertyName("scopes_supported")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string[] ScopesSupported { get; init; }

        [JsonPropertyName("bearer_methods_supported")]
        public string[] BearerMethodsSupported { get; init; }

        [JsonPropertyName("resource_name")]
        public string ResourceName { get; init; }
    }
}
