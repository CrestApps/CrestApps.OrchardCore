using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// In OpenID mode, points a client the MCP server refused to the protected resource metadata (RFC 9728), and answers a
/// token issued for another resource with <c>401 invalid_token</c> instead of <c>403</c>. Every other request goes to
/// the handler registered before this one, so other modules keep their own handling.
/// </summary>
internal sealed class McpAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly IAuthorizationMiddlewareResultHandler _inner;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpAuthorizationResultHandler"/> class.
    /// </summary>
    /// <param name="inner">The handler registered before this one.</param>
    public McpAuthorizationResultHandler(IAuthorizationMiddlewareResultHandler inner)
    {
        _inner = inner ?? new AuthorizationMiddlewareResultHandler();
    }

    /// <inheritdoc/>
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if ((authorizeResult.Challenged || authorizeResult.Forbidden) &&
            policy.Requirements.OfType<McpServerAuthorizationRequirement>().Any() &&
            context.RequestServices.GetRequiredService<IOptionsMonitor<McpServerOptions>>().CurrentValue.AuthenticationType == McpServerAuthenticationType.OpenId)
        {
            var site = await context.RequestServices.GetRequiredService<ISiteService>().GetSiteSettingsAsync();
            var settings = site.GetOrCreate<McpServerSettings>();
            var metadataUrl = McpProtectedResource.GetMetadataUrl(site.BaseUrl, settings, context.Request);

            // A token issued for another resource is an invalid token for this one (RFC 6750 and RFC 8707): the client
            // should get a token for this server, not give up as it would on 403.
            if (authorizeResult.Forbidden && context.Items.ContainsKey(McpProtectedResource.InvalidAudienceItem))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers[HeaderNames.WWWAuthenticate] = McpProtectedResource.GetInvalidTokenChallenge(metadataUrl);

                return;
            }

            // Without a trusted URL for the server there is no metadata to point to.
            if (authorizeResult.Challenged && metadataUrl is not null)
            {
                context.Response.OnStarting(() =>
                {
                    if (context.Response.StatusCode == StatusCodes.Status401Unauthorized)
                    {
                        context.Response.Headers[HeaderNames.WWWAuthenticate] = McpProtectedResource.AddResourceMetadata(context.Response.Headers[HeaderNames.WWWAuthenticate].ToString(), metadataUrl);
                    }

                    return Task.CompletedTask;
                });
            }
        }

        await _inner.HandleAsync(next, context, policy, authorizeResult);
    }
}
