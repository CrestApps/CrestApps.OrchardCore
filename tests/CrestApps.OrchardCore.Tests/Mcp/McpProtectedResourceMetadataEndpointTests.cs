using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Endpoints;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CrestApps.OrchardCore.Tests.Mcp;

/// <summary>
/// In OpenID mode the MCP server publishes its protected resource metadata (RFC 9728), so a client learns which
/// authorization server to ask and which resource to name; in the other modes there is none.
/// </summary>
public sealed class McpProtectedResourceMetadataEndpointTests
{
    [Fact]
    public async Task OpenIdMode_PublishesTheResourceAndItsAuthorizationServer()
    {
        var result = await McpProtectedResourceMetadataEndpoint.HandleAsync(
            CreateHttpContext(),
            new TestOptionsMonitor<McpServerOptions>(new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId }),
            SiteServiceFactory.Create(new McpServerSettings(), "https://example.com/tenant"));

        var metadata = Assert.IsType<JsonHttpResult<McpProtectedResourceMetadataEndpoint.ProtectedResourceMetadata>>(result).Value;

        Assert.Equal("https://example.com/tenant/mcp", metadata.Resource);
        Assert.Equal(["https://example.com/tenant/"], metadata.AuthorizationServers);
        Assert.Equal(["header"], metadata.BearerMethodsSupported);
        Assert.Null(metadata.ScopesSupported);
    }

    [Fact]
    public async Task OpenIdMode_TheResourceIsTheSiteBaseUrl_NotTheRequestsHost()
    {
        var result = await McpProtectedResourceMetadataEndpoint.HandleAsync(
            CreateHttpContext(),
            new TestOptionsMonitor<McpServerOptions>(new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId }),
            SiteServiceFactory.Create(new McpServerSettings(), "https://site.example.org"));

        var metadata = Assert.IsType<JsonHttpResult<McpProtectedResourceMetadataEndpoint.ProtectedResourceMetadata>>(result).Value;

        Assert.Equal("https://site.example.org/mcp", metadata.Resource);
        Assert.Equal(["https://site.example.org/"], metadata.AuthorizationServers);
    }

    [Fact]
    public async Task OpenIdMode_WithoutATrustedUrl_PublishesNothing()
    {
        var result = await McpProtectedResourceMetadataEndpoint.HandleAsync(
            CreateHttpContext(),
            new TestOptionsMonitor<McpServerOptions>(new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId }),
            SiteServiceFactory.Create(new McpServerSettings()));

        Assert.IsType<NotFound>(result);
    }

    [Fact]
    public async Task OpenIdMode_PublishesTheScopes()
    {
        var result = await McpProtectedResourceMetadataEndpoint.HandleAsync(
            CreateHttpContext(),
            new TestOptionsMonitor<McpServerOptions>(new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId }),
            SiteServiceFactory.Create(new McpServerSettings { OpenIdScopes = ["mcp", " mcp ", "profile"] }, "https://example.com/tenant"));

        var metadata = Assert.IsType<JsonHttpResult<McpProtectedResourceMetadataEndpoint.ProtectedResourceMetadata>>(result).Value;

        Assert.Equal(["mcp", "profile"], metadata.ScopesSupported);
    }

    [Fact]
    public async Task OpenIdMode_TheResourceStaysTheUrlClientsCall_WithACustomAudience()
    {
        // RFC 9728: a client refuses metadata whose resource is not the URL it called.
        var result = await McpProtectedResourceMetadataEndpoint.HandleAsync(
            CreateHttpContext(),
            new TestOptionsMonitor<McpServerOptions>(new McpServerOptions { AuthenticationType = McpServerAuthenticationType.OpenId }),
            SiteServiceFactory.Create(new McpServerSettings { OpenIdAudience = "urn:example:mcp", OpenIdAuthorizationServer = "https://login.example.com/" }, "https://example.com/tenant"));

        var metadata = Assert.IsType<JsonHttpResult<McpProtectedResourceMetadataEndpoint.ProtectedResourceMetadata>>(result).Value;

        Assert.Equal("https://example.com/tenant/mcp", metadata.Resource);
        Assert.Equal(["https://login.example.com/"], metadata.AuthorizationServers);
    }

    [Theory]
    [InlineData(McpServerAuthenticationType.ApiKey)]
    [InlineData(McpServerAuthenticationType.None)]
    public async Task OtherModes_PublishNothing(McpServerAuthenticationType authenticationType)
    {
        var result = await McpProtectedResourceMetadataEndpoint.HandleAsync(
            CreateHttpContext(),
            new TestOptionsMonitor<McpServerOptions>(new McpServerOptions { AuthenticationType = authenticationType }),
            SiteServiceFactory.Create(new McpServerSettings()));

        Assert.IsType<NotFound>(result);
    }

    private static DefaultHttpContext CreateHttpContext()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("example.com");
        httpContext.Request.PathBase = "/tenant";

        return httpContext;
    }
}
