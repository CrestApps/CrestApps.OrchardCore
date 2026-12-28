using System.Security.Claims;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Mcp;

public sealed class McpServerAuthorizationHandlerTests
{
    // ───────────────────────────────────────────────────────────────
    // Default configuration safety
    // ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Verifies that the audience is read from a token in either format of Orchard Core's OpenID server: one in the Data
    /// Protection format, the default, has only OpenIddict's own claims.
    /// </summary>
    [Theory]
    [InlineData("aud", "https://example.com/mcp", true)]
    [InlineData("oi_aud", "https://example.com/mcp", true)]
    [InlineData("oi_aud", "https://example.com/mcp/", true)]
    [InlineData("oi_aud", "https://example.com/api", false)]
    [InlineData("oi_prst", "https://example.com/mcp", false)]
    public void HasAudience_ReadsTheTokensOfEitherFormat(string claimType, string audience, bool expected)
    {
        // Arrange
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("oi_aud", "https://example.com/other"), new Claim(claimType, audience)], "Bearer"));

        // Act
        var result = McpProtectedResource.HasAudience(principal, ["https://example.com/mcp"]);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void DefaultOptions_AuthenticationType_IsOpenId()
    {
        var options = new McpServerOptions();

        Assert.Equal(McpServerAuthenticationType.OpenId, options.AuthenticationType);
    }

    [Fact]
    public void DefaultOptions_RequireAccessPermission_IsTrue()
    {
        var options = new McpServerOptions();

        Assert.True(options.RequireAccessPermission);
    }

    [Fact]
    public void DefaultOptions_ApiKey_IsNull()
    {
        var options = new McpServerOptions();

        Assert.Null(options.ApiKey);
    }

    [Fact]
    public void AccessMcpServerPermission_IsSecurityCritical()
    {
        Assert.True(McpServerPermissionsProvider.AccessMcpServer.IsSecurityCritical);
    }

    // ───────────────────────────────────────────────────────────────
    // AuthenticationType = None
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task None_AnonymousUser_Succeeds()
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.None,
        });

        var context = CreateContext(CreateAnonymousPrincipal());
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task None_AuthenticatedUser_Succeeds()
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.None,
        });

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    // ───────────────────────────────────────────────────────────────
    // AuthenticationType = ApiKey
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApiKey_AuthenticatedWithCorrectScheme_Succeeds()
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.ApiKey,
        });

        var context = CreateContext(CreateAuthenticatedPrincipal(McpApiKeyAuthenticationDefaults.AuthenticationScheme));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task ApiKey_AuthenticatedWithDifferentScheme_DoesNotSucceed()
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.ApiKey,
        });

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task ApiKey_AnonymousUser_DoesNotSucceed()
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.ApiKey,
        });

        var context = CreateContext(CreateAnonymousPrincipal());
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    // ───────────────────────────────────────────────────────────────
    // AuthenticationType = OpenId, RequireAccessPermission = true
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task OpenId_RequirePermission_AuthenticatedWithPermission_Succeeds()
    {
        var handler = CreateHandler(
            new McpServerOptions
            {
                AuthenticationType = McpServerAuthenticationType.OpenId,
                RequireAccessPermission = true,
            },
            authorizeResult: true);

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_RequirePermission_AuthenticatedWithoutPermission_DoesNotSucceed()
    {
        var handler = CreateHandler(
            new McpServerOptions
            {
                AuthenticationType = McpServerAuthenticationType.OpenId,
                RequireAccessPermission = true,
            },
            authorizeResult: false);

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_RequirePermission_AnonymousUser_DoesNotSucceed()
    {
        var handler = CreateHandler(
            new McpServerOptions
            {
                AuthenticationType = McpServerAuthenticationType.OpenId,
                RequireAccessPermission = true,
            },
            authorizeResult: true);

        var context = CreateContext(CreateAnonymousPrincipal());
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    // ───────────────────────────────────────────────────────────────
    // AuthenticationType = OpenId, RequireAccessPermission = false
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task OpenId_NoPermissionRequired_AuthenticatedUser_Succeeds()
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.OpenId,
            RequireAccessPermission = false,
        });

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_NoPermissionRequired_AnonymousUser_DoesNotSucceed()
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.OpenId,
            RequireAccessPermission = false,
        });

        var context = CreateContext(CreateAnonymousPrincipal());
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    // ───────────────────────────────────────────────────────────────
    // Default / fallback behavior (unrecognized enum value falls through to OpenId)
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task DefaultFallback_AuthenticatedWithPermission_Succeeds()
    {
        var handler = CreateHandler(
            new McpServerOptions
            {
                AuthenticationType = (McpServerAuthenticationType)999,
                RequireAccessPermission = true,
            },
            authorizeResult: true);

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task DefaultFallback_AnonymousUser_DoesNotSucceed()
    {
        var handler = CreateHandler(
            new McpServerOptions
            {
                AuthenticationType = (McpServerAuthenticationType)999,
                RequireAccessPermission = false,
            });

        var context = CreateContext(CreateAnonymousPrincipal());
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    // ───────────────────────────────────────────────────────────────
    // Cross-authentication scheme security tests
    // ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Bearer")]
    [InlineData("Cookies")]
    [InlineData("OpenIdConnect")]
    public async Task ApiKey_AuthenticatedWithNonApiKeyScheme_DoesNotSucceed(string scheme)
    {
        var handler = CreateHandler(new McpServerOptions
        {
            AuthenticationType = McpServerAuthenticationType.ApiKey,
        });

        var context = CreateContext(CreateAuthenticatedPrincipal(scheme));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_RequirePermission_ApiKeySchemeUser_WithoutPermission_DoesNotSucceed()
    {
        var handler = CreateHandler(
            new McpServerOptions
            {
                AuthenticationType = McpServerAuthenticationType.OpenId,
                RequireAccessPermission = true,
            },
            authorizeResult: false);

        var context = CreateContext(CreateAuthenticatedPrincipal(McpApiKeyAuthenticationDefaults.AuthenticationScheme));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    // ───────────────────────────────────────────────────────────────
    // Helpers
    // ───────────────────────────────────────────────────────────────

    // ───────────────────────────────────────────────────────────────
    // OpenID: the token must be issued for this MCP server (RFC 8707)
    // ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task OpenId_ATokenIssuedForAnotherAudience_IsRefused()
    {
        var handler = CreateHandler(new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId, RequireAccessPermission = false });

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer", audience: "https://example.com/api"));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);

        context = CreateContext(CreateAuthenticatedPrincipal("Bearer", audience: null));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_TheAudienceTheSettingsName_IsAcceptedBesideTheServersUrl()
    {
        var handler = CreateHandler(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId, RequireAccessPermission = false },
            settings: new McpServerSettings { OpenIdAudience = "urn:example:mcp" });

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer", audience: "urn:example:mcp"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);

        context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_WithoutABaseUrlOrAllowedHosts_TheRequestsHostIsNotTrusted()
    {
        // Any host could be named in the request, so a token for it proves nothing.
        var handler = CreateHandler(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId, RequireAccessPermission = false },
            baseUrl: null);

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_WithAllowedHosts_TheRequestsHostIsTrusted()
    {
        var handler = CreateHandler(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId, RequireAccessPermission = false },
            settings: new McpServerSettings { AllowedHosts = ["example.com"] },
            baseUrl: null);

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_TheSiteBaseUrl_WinsOverTheRequestsHost()
    {
        var handler = CreateHandler(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId, RequireAccessPermission = false },
            baseUrl: "https://site.example.org");

        var context = CreateContext(CreateAuthenticatedPrincipal("Bearer"));
        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);

        context = CreateContext(CreateAuthenticatedPrincipal("Bearer", audience: "https://site.example.org/mcp"));
        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task OpenId_ATokenForAnotherAudience_MarksTheRequestForInvalidToken()
    {
        var httpContext = CreateHttpContext();
        var handler = CreateHandler(
            new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId, RequireAccessPermission = false },
            httpContext: httpContext);

        await handler.HandleAsync(CreateContext(CreateAuthenticatedPrincipal("Bearer", audience: "https://example.com/api")));

        Assert.True(httpContext.Items.ContainsKey(McpProtectedResource.InvalidAudienceItem));
    }

    [Theory]
    [InlineData(null, "Bearer resource_metadata=\"https://example.com/m\"")]
    [InlineData("Bearer", "Bearer resource_metadata=\"https://example.com/m\"")]
    [InlineData("Bearer error=\"invalid_token\"", "Bearer error=\"invalid_token\", resource_metadata=\"https://example.com/m\"")]
    public void ARefusal_PointsToTheProtectedResourceMetadata(string current, string expected)
        => Assert.Equal(expected, McpProtectedResource.AddResourceMetadata(current, "https://example.com/m"));

    [Fact]
    public void TheResourceAndItsMetadata_LiveUnderTheTenant()
    {
        var request = CreateHttpContext().Request;
        var settings = new McpServerSettings { AllowedHosts = ["example.com"] };

        Assert.Equal("https://example.com/tenant/mcp", McpProtectedResource.GetResourceUrl(null, settings, request));
        Assert.Equal("https://example.com/tenant/.well-known/oauth-protected-resource/mcp", McpProtectedResource.GetMetadataUrl(null, settings, request));
        Assert.Equal("https://example.com/tenant/", McpProtectedResource.GetAuthorizationServer(null, settings, request));
        Assert.Null(McpProtectedResource.GetResourceUrl(null, new McpServerSettings(), request));
        Assert.Equal("https://site.example.org/mcp", McpProtectedResource.GetResourceUrl("https://site.example.org/", new McpServerSettings(), request));
    }

    [Theory]
    [InlineData("example.com", "203.0.113.7", "https://example.com/")]
    [InlineData("api.example.com", "203.0.113.7", "https://api.example.com/")]
    [InlineData("localhost:5001", "127.0.0.1", "https://localhost:5001/")]
    [InlineData("[::1]:5001", "::1", "https://[::1]:5001/")]
    [InlineData("localhost:5001", "203.0.113.7", null)]
    [InlineData("127.0.0.1:5001", "203.0.113.7", null)]
    [InlineData("dev.localhost", "203.0.113.7", null)]
    [InlineData("evil.example.net", "203.0.113.7", null)]
    public void TheRequestsHost_IsTrusted_OnlyWhenItIsAnAllowedHost_OrLoopbackFromThisMachine(string host, string remoteAddress, string expected)
    {
        // A request may name any host; only one the server answers to may become the resource a token must name. A remote
        // request naming localhost would otherwise make a token for a developer's local MCP server valid here.
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(remoteAddress);
        var request = httpContext.Request;
        request.Scheme = "https";
        request.Host = new HostString(host);
        var settings = new McpServerSettings { AllowedHosts = ["example.com", "*.example.com"] };

        Assert.Equal(expected, McpProtectedResource.GetTrustedBaseUrl(null, settings, request));
        Assert.Equal(expected is null ? null : expected + ".well-known/oauth-protected-resource/mcp", McpProtectedResource.GetMetadataUrl(null, settings, request));
    }

    [Fact]
    public void TheHostsThatHostFilteringAllows_AreTrustedToo()
    {
        using var services = new ServiceCollection()
            .Configure<Microsoft.AspNetCore.HostFiltering.HostFilteringOptions>(options => options.AllowedHosts = ["filtered.example.com"])
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("filtered.example.com");

        Assert.Equal("https://filtered.example.com/", McpProtectedResource.GetTrustedBaseUrl(null, new McpServerSettings(), httpContext.Request));

        httpContext.Request.Host = new HostString("other.example.com");
        Assert.Null(McpProtectedResource.GetTrustedBaseUrl(null, new McpServerSettings(), httpContext.Request));
    }

    [Fact]
    public void WithoutATrustedUrl_TheInvalidTokenChallengeLeavesOutTheMetadata()
    {
        Assert.Null(McpProtectedResource.GetMetadataUrl(null, new McpServerSettings(), CreateHttpContext().Request));
        Assert.DoesNotContain("resource_metadata", McpProtectedResource.GetInvalidTokenChallenge(null), StringComparison.Ordinal);
    }

    private static McpServerAuthorizationHandler CreateHandler(
        McpServerOptions options,
        bool authorizeResult = false,
        McpServerSettings settings = null,
        string baseUrl = "https://example.com/tenant",
        HttpContext httpContext = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = httpContext ?? CreateHttpContext() });
        services.AddSingleton(SiteServiceFactory.Create(settings ?? new McpServerSettings(), baseUrl));
        services.AddSingleton(Options.Create(options));
        // The handler reads its options through IOptionsMonitor, so register a monitor over the same values.
        services.AddSingleton<Microsoft.Extensions.Options.IOptionsMonitor<McpServerOptions>>(
            new CrestApps.OrchardCore.Tests.Telephony.Doubles.TestOptionsMonitor<McpServerOptions>(options));

        var authServiceMock = new Mock<IAuthorizationService>();
        authServiceMock
            .Setup(s => s.AuthorizeAsync(
                It.IsAny<ClaimsPrincipal>(),
        It.IsAny<object>(),
        It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(authorizeResult
        ? AuthorizationResult.Success()
        : AuthorizationResult.Failed());

        services.AddSingleton(authServiceMock.Object);

        var serviceProvider = services.BuildServiceProvider();

        return new McpServerAuthorizationHandler(serviceProvider);
    }

    private static AuthorizationHandlerContext CreateContext(ClaimsPrincipal user)
    {
        var requirement = new McpServerAuthorizationRequirement();

        return new AuthorizationHandlerContext(
            [requirement],
            user,
            resource: null);
    }

    private static ClaimsPrincipal CreateAnonymousPrincipal()
    {
        return new ClaimsPrincipal(new ClaimsIdentity());
    }

    private static DefaultHttpContext CreateHttpContext()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("example.com");
        httpContext.Request.PathBase = "/tenant";
        httpContext.Request.Path = "/mcp";

        return httpContext;
    }

    private static ClaimsPrincipal CreateAuthenticatedPrincipal(string authenticationScheme, string audience = "https://example.com/tenant/mcp")
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "test-user"),
            new(ClaimTypes.Name, "Test User"),
        };

        if (audience is not null)
        {
            claims.Add(new Claim(McpProtectedResource.AudienceClaimType, audience));
        }

        var identity = new ClaimsIdentity(claims, authenticationScheme);

        return new ClaimsPrincipal(identity);
    }
}
