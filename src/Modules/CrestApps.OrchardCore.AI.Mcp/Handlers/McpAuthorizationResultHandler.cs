using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Tells an MCP client that is refused in OpenID mode where to find the MCP server's protected resource metadata, as the
/// MCP authorization spec asks: the 401 carries <c>WWW-Authenticate: Bearer resource_metadata="..."</c>. Every other
/// request is handled as ASP.NET Core does.
/// </summary>
internal sealed class McpAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _inner = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged &&
            policy.Requirements.OfType<McpServerAuthorizationRequirement>().Any() &&
            context.RequestServices.GetRequiredService<IOptionsMonitor<McpServerOptions>>().CurrentValue.AuthenticationType == McpServerAuthenticationType.OpenId)
        {
            var metadataUrl = McpProtectedResource.GetMetadataUrl(context.Request);

            context.Response.OnStarting(() =>
            {
                if (context.Response.StatusCode == StatusCodes.Status401Unauthorized)
                {
                    context.Response.Headers[HeaderNames.WWWAuthenticate] = McpProtectedResource.AddResourceMetadata(context.Response.Headers[HeaderNames.WWWAuthenticate].ToString(), metadataUrl);
                }

                return Task.CompletedTask;
            });
        }

        return _inner.HandleAsync(next, context, policy, authorizeResult);
    }
}
