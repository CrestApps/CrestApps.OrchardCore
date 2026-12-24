using System.Security.Claims;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

internal sealed class McpServerAuthorizationHandler : AuthorizationHandler<McpServerAuthorizationRequirement>
{
    private readonly IServiceProvider _serviceProvider;

    private IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The service provider.</param>
    public McpServerAuthorizationHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        McpServerAuthorizationRequirement requirement)
    {
        var options = _serviceProvider.GetRequiredService<IOptionsMonitor<McpServerOptions>>().CurrentValue;

        switch (options.AuthenticationType)
        {
            case McpServerAuthenticationType.None:
                // Allow anonymous access.
                context.Succeed(requirement);
                break;

            case McpServerAuthenticationType.ApiKey:
                // For API key auth, check if the user is authenticated via the McpApiKey scheme.

                if (context.User.Identity?.IsAuthenticated == true &&
                    context.User.Identity.AuthenticationType == McpApiKeyAuthenticationDefaults.AuthenticationScheme)
                {
                    context.Succeed(requirement);
                }

                break;

            case McpServerAuthenticationType.OpenId:
            default:
                // For OpenId auth, check if the user is authenticated.

                if (context.User.Identity?.IsAuthenticated == true)
                {
                    // A token is used only on the server it was issued for (RFC 8707): one issued for another API of
                    // the same authorization server is refused, and the token is never passed on to other services.
                    if (!await HasThisServersAudienceAsync(context.User))
                    {
                        var httpContext = _serviceProvider.GetService<IHttpContextAccessor>()?.HttpContext;

                        if (httpContext is not null)
                        {
                            httpContext.Items[McpProtectedResource.InvalidAudienceItem] = true;
                        }

                        break;
                    }

                    if (!options.RequireAccessPermission)
                    {
                        // Permission not required, just need authentication.
                        context.Succeed(requirement);
                    }
                    else
                    {
                        // Permission required, check if the user has the AccessMcpServer permission.
                        _authorizationService ??= _serviceProvider.GetRequiredService<IAuthorizationService>();

                        if (await _authorizationService.AuthorizeAsync(context.User, McpServerPermissionsProvider.AccessMcpServer))
                        {
                            context.Succeed(requirement);
                        }
                    }
                }

                break;
        }
    }

    private async Task<bool> HasThisServersAudienceAsync(ClaimsPrincipal user)
    {
        var request = _serviceProvider.GetService<IHttpContextAccessor>()?.HttpContext?.Request;

        if (request is null)
        {
            return false;
        }

        var site = await _serviceProvider.GetRequiredService<ISiteService>().GetSiteSettingsAsync();

        return McpProtectedResource.HasAudience(user, McpProtectedResource.GetAcceptedAudiences(site.BaseUrl, site.GetOrCreate<McpServerSettings>(), request));
    }
}

internal sealed class McpServerAuthorizationRequirement : IAuthorizationRequirement
{
}
