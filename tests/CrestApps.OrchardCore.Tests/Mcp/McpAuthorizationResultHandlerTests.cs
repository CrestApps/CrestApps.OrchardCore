using System.Security.Claims;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Mcp;

/// <summary>
/// A token issued for another resource gets <c>401 invalid_token</c> with the protected resource metadata, through the
/// real authorization middleware, and other requests go to the handler registered before the MCP one.
/// </summary>
public sealed class McpAuthorizationResultHandlerTests
{
    [Fact]
    public async Task ATokenForAnotherResource_Gets401InvalidTokenWithTheResourceMetadata()
    {
        var httpContext = await RunAsync(CreateUser("https://example.com/api"));

        Assert.Equal(StatusCodes.Status401Unauthorized, httpContext.Response.StatusCode);

        var challenge = httpContext.Response.Headers[HeaderNames.WWWAuthenticate].ToString();

        Assert.Contains("error=\"invalid_token\"", challenge, StringComparison.Ordinal);
        Assert.Contains("resource_metadata=\"https://example.com/tenant/.well-known/oauth-protected-resource/mcp\"", challenge, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATokenForThisServer_ReachesTheEndpoint()
    {
        var reached = false;
        var httpContext = await RunAsync(CreateUser("https://example.com/tenant/mcp"), () => reached = true);

        Assert.True(reached);
        Assert.Equal(StatusCodes.Status200OK, httpContext.Response.StatusCode);
    }

    [Fact]
    public async Task OtherRequests_GoToThePreviousHandler()
    {
        var inner = new RecordingResultHandler();
        var handler = new McpAuthorizationResultHandler(inner);
        var httpContext = new DefaultHttpContext();

        await handler.HandleAsync(_ => Task.CompletedTask, httpContext, new AuthorizationPolicyBuilder().RequireAssertion(_ => false).Build(), PolicyAuthorizationResult.Forbid());

        Assert.True(inner.Called);
    }

    private static async Task<HttpContext> RunAsync(ClaimsPrincipal user, Action onEndpoint = null)
    {
        var httpContext = new DefaultHttpContext { User = user };
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("example.com");
        httpContext.Request.PathBase = "/tenant";
        httpContext.Request.Path = "/mcp";

        var options = new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId, RequireAccessPermission = false };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouting();
        services.AddAuthorization();
        services.RemoveAll<IAuthorizationMiddlewareResultHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler>(new McpAuthorizationResultHandler(new AuthorizationMiddlewareResultHandler()));
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = httpContext });
        services.AddSingleton<ISiteService>(SiteServiceFactory.Create(new McpServerSettings(), "https://example.com/tenant"));
        services.AddSingleton<IOptionsMonitor<McpServerOptions>>(new TestOptionsMonitor<McpServerOptions>(options));
        services.AddScoped<IAuthorizationHandler, McpServerAuthorizationHandler>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        httpContext.RequestServices = scope.ServiceProvider;

        var policy = new AuthorizationPolicyBuilder().AddRequirements(new McpServerAuthorizationRequirement()).Build();
        httpContext.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(policy), "mcp"));

        var middleware = ActivatorUtilities.CreateInstance<AuthorizationMiddleware>(provider, (RequestDelegate)(_ =>
        {
            onEndpoint?.Invoke();

            return Task.CompletedTask;
        }));

        await middleware.Invoke(httpContext);

        return httpContext;
    }

    private static ClaimsPrincipal CreateUser(string audience)
        => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "user-1"),
            new Claim(McpProtectedResource.AudienceClaimType, audience),
        ], "Bearer"));

    private sealed class RecordingResultHandler : IAuthorizationMiddlewareResultHandler
    {
        public bool Called { get; private set; }

        public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
        {
            Called = true;

            return Task.CompletedTask;
        }
    }
}
