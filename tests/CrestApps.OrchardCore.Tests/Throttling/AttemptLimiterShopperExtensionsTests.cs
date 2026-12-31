using System.Net;
using System.Security.Claims;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Moq;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// What a request counts against: the shopper's own policy when they can be told apart, and the policy of the network when
/// every visitor may share it, so that nobody goes without a limit.
/// </summary>
public sealed class AttemptLimiterShopperExtensionsTests
{
    [Theory]
    [InlineData("203.0.113.7", null)]
    [InlineData("203.0.113.7", "ana")]
    public async Task AcquireForShopperAndSharedNetwork_CountsAPublicAddress_UnderTheShoppersPolicyOnly(string address, string userName)
    {
        // Arrange
        var limiter = CreateLimiter();

        // Act
        await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", CreateRequest(address, userName), TestContext.Current.CancellationToken);

        // Assert
        limiter.Verify(value => value.AcquireAsync("own", address, It.IsAny<CancellationToken>()), Times.Once);
        limiter.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("10.0.0.4", "10.0.0.4")]
    [InlineData("127.0.0.1", "127.0.0.1")]
    [InlineData("::1", "::/64")]
    public async Task AcquireForShopperAndSharedNetwork_CountsAGuestWhoCantBeToldApart_UnderTheNetworksPolicy(string address, string key)
    {
        // Arrange
        var limiter = CreateLimiter();

        // Act
        await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", CreateRequest(address, userName: null), TestContext.Current.CancellationToken);

        // Assert
        limiter.Verify(value => value.AcquireAsync("shared", key, It.IsAny<CancellationToken>()), Times.Once);
        limiter.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AcquireForShopperAndSharedNetwork_CountsASignedInShopperThere_UnderBothPolicies()
    {
        // Arrange
        var limiter = CreateLimiter();
        var httpContext = CreateRequest("10.0.0.4", "ana");

        // Act
        await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", httpContext, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual("10.0.0.4", ClientNetworkKey.From(httpContext));
        limiter.Verify(value => value.AcquireAsync("own", ClientNetworkKey.From(httpContext), It.IsAny<CancellationToken>()), Times.Once);
        limiter.Verify(value => value.AcquireAsync("shared", "10.0.0.4", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// An attempt that the others' use of the network refuses takes nothing from the shopper, who would stay refused after
    /// the network's window ended.
    /// </summary>
    [Fact]
    public async Task AcquireForShopperAndSharedNetwork_DoesntCountAShopper_TheNetworksPolicyRefuses()
    {
        // Arrange
        var limiter = CreateLimiter();

        limiter.Setup(value => value.AcquireAsync("shared", "10.0.0.4", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(5)));

        // Act
        var result = await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", CreateRequest("10.0.0.4", "ana"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Allowed);
        Assert.Equal(TimeSpan.FromMinutes(5), result.RetryAfter);
        limiter.Verify(value => value.AcquireAsync("own", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// A shopper who used up their own limit takes nothing from the limit of the others.
    /// </summary>
    [Fact]
    public async Task AcquireForShopperAndSharedNetwork_DoesntCountARefusedShopper_AgainstTheNetwork()
    {
        // Arrange
        var limiter = CreateLimiter();

        limiter.Setup(value => value.PeekAsync("own", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(40)));

        // Act
        var result = await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", CreateRequest("10.0.0.4", "ana"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Allowed);
        Assert.Equal(TimeSpan.FromMinutes(40), result.RetryAfter);
        limiter.Verify(value => value.AcquireAsync("shared", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Mock<IAttemptLimiter> CreateLimiter()
    {
        var limiter = new Mock<IAttemptLimiter>();

        limiter.Setup(value => value.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 1, TimeSpan.Zero));
        limiter.Setup(value => value.PeekAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(true, 1, TimeSpan.Zero));

        return limiter;
    }

    private static DefaultHttpContext CreateRequest(string address, string userName)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = IPAddress.Parse(address);

        if (userName is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userName), new Claim(ClaimTypes.Name, userName)], "Test"));
        }

        return httpContext;
    }
}
