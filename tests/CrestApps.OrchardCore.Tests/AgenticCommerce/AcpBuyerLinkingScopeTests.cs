using System.Security.Claims;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Acp;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// A buyer's OAuth token makes an agent checkout the buyer's only with the <c>dev.ucp.shopping.checkout:manage</c> scope
/// the buyer consented to, in ACP as in UCP. Without it the checkout belongs to nobody until the hand-off link.
/// </summary>
public sealed class AcpBuyerLinkingScopeTests
{
    private const string ClientId = "agent-client";

    [Fact]
    public async Task SignIn_ABuyersTokenWithoutTheCheckoutScope_DoesNotCheckOutAsTheBuyer()
    {
        // Arrange
        var httpContext = Request(UcpIdentityScopes.OrderRead);

        // Act
        var (request, error) = await AcpRequestFilter.SignInAsync(httpContext, [], AcpConstants.Versions[^1]);

        // Assert
        Assert.Null(error);
        Assert.Null(request.Context.UserId);
        Assert.Equal("buyer-1", request.LinkedUserId);
    }

    [Fact]
    public async Task SignIn_ABuyersTokenWithTheCheckoutScope_ChecksOutAsTheBuyer()
    {
        // Arrange
        var httpContext = Request(UcpIdentityScopes.CheckoutManage);

        // Act
        var (request, error) = await AcpRequestFilter.SignInAsync(httpContext, [], AcpConstants.Versions[^1]);

        // Assert
        Assert.Null(error);
        Assert.Equal("buyer-1", request.Context.UserId);
    }

    [Theory]
    [InlineData(null, "buyer-1", null)]
    [InlineData(UcpIdentityScopes.OrderRead, "buyer-1", null)]
    [InlineData(UcpIdentityScopes.CheckoutManage, "buyer-1", "buyer-1")]
    [InlineData(UcpIdentityScopes.CheckoutManage, null, null)]
    public void CheckoutUserId_NeedsTheCheckoutScope(string scope, string userId, string expected)
    {
        // Arrange
        var authentication = new AgentAuthentication
        {
            Platform = new AgentPlatform(),
            UserId = userId,
            Scopes = scope is null ? [] : [scope],
        };

        // Act and Assert
        Assert.Equal(expected, authentication.CheckoutUserId);
    }

    private static DefaultHttpContext Request(string scope)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("client_id", ClientId),
                new Claim("sub", "buyer-1"),
                new Claim("scope", scope),
            ],
            "Bearer"));

        var authenticationService = new Mock<IAuthenticationService>();
        authenticationService
            .Setup(service => service.AuthenticateAsync(It.IsAny<HttpContext>(), It.IsAny<string>()))
            .ReturnsAsync(AuthenticateResult.Success(new AuthenticationTicket(principal, "Api")));

        var platforms = new Mock<IAgentPlatformStore>();
        platforms
            .Setup(store => store.FindByClientIdAsync(ClientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPlatform { ItemId = "platform-1", OAuthClientId = ClientId, Protocols = [AgenticCommerceConstants.Protocols.Acp] });

        var services = new ServiceCollection();

        services.AddSingleton(authenticationService.Object);
        services.AddSingleton(new AgentPlatformAuthenticator(platforms.Object, NullLogger<AgentPlatformAuthenticator>.Instance));

        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        httpContext.Request.Headers.Authorization = "Bearer eyJ.token";

        return httpContext;
    }
}
