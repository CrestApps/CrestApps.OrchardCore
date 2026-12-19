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

        var settings = await siteService.GetSettingsAsync<McpServerSettings>();

        return TypedResults.Json(new ProtectedResourceMetadata
        {
            Resource = McpProtectedResource.GetAudience(settings, httpContext.Request),
            AuthorizationServers = [McpProtectedResource.GetAuthorizationServer(settings, httpContext.Request)],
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

        [JsonPropertyName("bearer_methods_supported")]
        public string[] BearerMethodsSupported { get; init; }

        [JsonPropertyName("resource_name")]
        public string ResourceName { get; init; }
    }
}
