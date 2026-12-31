using System.Diagnostics.Metrics;
using System.Net;
using System.Security.Claims;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// What a request counts against: the shopper's own policy when they can be told apart, and the policy of the network when
/// every visitor may share it, so that nobody goes without a limit. A request without an address, as from a proxy that
/// connects over a Unix socket, comes from such a network too.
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
    [InlineData(null, ClientNetworkKey.Unknown)]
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

    [Theory]
    [InlineData("10.0.0.4", "10.0.0.4")]
    [InlineData(null, ClientNetworkKey.Unknown)]
    public async Task AcquireForShopperAndSharedNetwork_CountsASignedInShopperThere_UnderBothPolicies(string address, string key)
    {
        // Arrange
        var limiter = CreateLimiter();
        var httpContext = CreateRequest(address, "ana");

        // Act
        await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", httpContext, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEqual(key, ClientNetworkKey.From(httpContext));
        limiter.Verify(value => value.AcquireAsync("own", ClientNetworkKey.From(httpContext), It.IsAny<CancellationToken>()), Times.Once);
        limiter.Verify(value => value.AcquireAsync("shared", key, It.IsAny<CancellationToken>()), Times.Once);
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
    /// A shopper who used up their own limit is refused before the network is counted, and the refusal is recorded once, as
    /// any other is.
    /// </summary>
    [Fact]
    public async Task AcquireForShopperAndSharedNetwork_RecordsTheRefusalOfAShopperOnce_AndDoesntCountTheNetwork()
    {
        // Arrange: names of this test only, since the meter is the process's.
        var own = "own-" + Guid.NewGuid();
        var shared = "shared-" + Guid.NewGuid();
        var options = new AttemptLimitOptions();
        options.AddPolicy(own, 2, TimeSpan.FromHours(1));
        options.AddPolicy(shared, 10, TimeSpan.FromHours(1));

        var limiter = new DistributedAttemptLimiter(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            new Clock(),
            Options.Create(options),
            NullLogger<DistributedAttemptLimiter>.Instance);
        var refusals = new List<string>();
        using var listener = new MeterListener();

        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            // By name: the counter is made when it is first used, which can be while this listener starts.
            if (instrument.Name == "crestapps.throttling.refusals")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Value is string policy && (policy == own || policy == shared))
                {
                    refusals.Add(policy);
                }
            }
        });
        listener.Start();

        // Act
        var results = new List<AttemptLimitResult>();

        for (var i = 0; i < 3; i++)
        {
            results.Add(await limiter.AcquireForShopperAndSharedNetworkAsync(own, shared, CreateRequest("10.0.0.4", "ana"), TestContext.Current.CancellationToken));
        }

        // Assert
        Assert.Equal([true, true, false], results.Select(result => result.Allowed));
        Assert.InRange(results[2].RetryAfter, TimeSpan.FromMinutes(59), TimeSpan.FromHours(1));
        Assert.Equal([own], refusals);
        Assert.Equal(8, (await limiter.PeekAsync(shared, "10.0.0.4", TestContext.Current.CancellationToken)).Remaining);
    }

    /// <summary>
    /// The shopper's window can end between the question and the count: the attempt is then counted once for them and once
    /// for the network, as any other.
    /// </summary>
    [Fact]
    public async Task AcquireForShopperAndSharedNetwork_CountsAShopper_WhoseWindowJustEnded()
    {
        // Arrange
        var limiter = CreateLimiter();

        limiter.Setup(value => value.PeekAsync("own", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMilliseconds(1)));

        // Act
        var result = await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", CreateRequest("10.0.0.4", "ana"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Allowed);
        limiter.Verify(value => value.AcquireAsync("own", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        limiter.Verify(value => value.AcquireAsync("shared", "10.0.0.4", It.IsAny<CancellationToken>()), Times.Once);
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
        httpContext.Connection.RemoteIpAddress = address is null ? null : IPAddress.Parse(address);

        if (userName is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userName), new Claim(ClaimTypes.Name, userName)], "Test"));
        }

        return httpContext;
    }
}
