using System.Security.Claims;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking;
using static CrestApps.OrchardCore.Tests.Throttling.LimitedRequests;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// The key that names a shopper and the network every visitor may share, and the counters that read it.
/// </summary>
public sealed class ShopperOrSharedNetworkKeyTests
{
    [Theory]

    // An address of the visitor's own: the network, as before, whoever they are and whatever they ask for.
    [InlineData(PublicAddress, null, "checkout:a", false, PublicAddress, null)]
    [InlineData(PublicAddress, "ana", "checkout:a", false, PublicAddress, null)]
    [InlineData("2001:db8:1:1::10", null, null, false, "2001:db8:1:1::/64", null)]

    // An address everybody may share: the shopper, and that address.
    [InlineData(UnappliedProxy, null, "checkout:a", false, "checkout:a", UnappliedProxy)]
    [InlineData(UnappliedProxy, "ana", "checkout:a", false, "user:ana", UnappliedProxy)]
    [InlineData("::1", null, "checkout:a", false, "checkout:a", "::/64")]
    [InlineData(SocketProxy, null, "checkout:a", false, "checkout:a", ClientNetworkKey.Unknown)]

    // Nothing tells the guest apart: the address alone.
    [InlineData(UnappliedProxy, null, null, false, null, UnappliedProxy)]
    [InlineData(UnappliedProxy, null, "", false, null, UnappliedProxy)]

    // By account alone, wherever the customer comes from. A guest still counts by their network.
    [InlineData(PublicAddress, "ana", null, true, "user:ana", null)]
    [InlineData(UnappliedProxy, "ana", null, true, "user:ana", null)]
    [InlineData(PublicAddress, null, null, true, PublicAddress, null)]
    [InlineData(UnappliedProxy, null, null, true, null, UnappliedProxy)]

    // What a request names can't pass for another network or another shopper.
    [InlineData(UnappliedProxy, null, "account:#shopper:user:ana", false, "account:#shopper:user:ana", UnappliedProxy)]
    [InlineData(UnappliedProxy, null, "shared-network:10.9.9.9", false, "shared-network:10.9.9.9", UnappliedProxy)]
    public void TheKey_NamesTheShopper_AndTheNetworkEverybodyMayShare(string address, string userName, string guestKey, bool signedInByUser, string shopper, string sharedNetwork)
    {
        // Act
        var key = ClientNetworkKey.ForShopperOrSharedNetwork(Create(address, userName), guestKey, signedInByUser);

        // Assert: on a network everybody may share, the shopper counts at that network.
        Assert.Equal(sharedNetwork, ClientNetworkKey.GetSharedNetwork(key));
        Assert.Equal(shopper is null || sharedNetwork is null ? shopper : $"shared-network:{sharedNetwork}#shopper:{shopper}", ClientNetworkKey.GetShopper(key));

        // The services that count wrong codes are handed the key, and read it as an address first.
        if (!signedInByUser)
        {
            Assert.Equal(key, ClientNetworkKey.FromAddress(key));
        }
    }

    /// <summary>
    /// The connection decides who a request counts as. A forwarded address no trusted proxy gave changes nothing.
    /// </summary>
    [Theory]
    [InlineData(PublicAddress)]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public void AForwardedAddress_DoesntChangeTheKey(string address)
    {
        // Arrange
        var plain = ClientNetworkKey.ForShopperOrSharedNetwork(Create(address), "checkout:a");
        var httpContext = Create(address);
        httpContext.Request.Headers["X-Forwarded-For"] = "198.51.100.9";
        httpContext.Request.Headers["Forwarded"] = "for=198.51.100.9";
        httpContext.Request.Headers["X-Real-IP"] = "198.51.100.9";

        // Act & Assert
        Assert.Equal(plain, ClientNetworkKey.ForShopperOrSharedNetwork(httpContext, "checkout:a"));
    }

    [Fact]
    public void SomebodySignedInWithoutAnId_CountsAsAGuest()
    {
        // Arrange
        var httpContext = Create(UnappliedProxy);
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([], "Test"));

        // Act
        var key = ClientNetworkKey.ForShopperOrSharedNetwork(httpContext, "checkout:a", signedInByUser: true);

        // Assert
        Assert.Equal(ClientNetworkKey.ForShopperOrSharedNetwork(Create(UnappliedProxy), "checkout:a"), key);
    }

    [Theory]
    [InlineData("203.0.113.7")]
    [InlineData("unknown")]
    [InlineData("user:ana")]
    [InlineData("agent-platform:acp#buyer:b1")]
    public void AnyOtherKey_IsTheShoppersAlone(string key)
    {
        Assert.Equal(key, ClientNetworkKey.GetShopper(key));
        Assert.Null(ClientNetworkKey.GetSharedNetwork(key));
    }

    [Fact]
    public async Task AWrongCode_CountsForTheShopper_AndForTheNetwork()
    {
        // Arrange
        var limiter = CreateLimiter(own: 2, shared: 3);
        var ana = Key("a");
        var ben = Key("b");
        var cleo = Key("c");

        // Act & Assert: Ana's two failures stop her, and nobody else.
        await FailAsync(limiter, ana, 2);
        Assert.False(await MayTryAsync(limiter, ana));
        Assert.True(await MayTryAsync(limiter, ben));

        // The third failure of the network stops everybody there, somebody without a key of their own included.
        await FailAsync(limiter, ben, 1);
        Assert.False(await MayTryAsync(limiter, cleo));
        Assert.False(await MayTryAsync(limiter, Key(null)));
        Assert.True(await MayTryAsync(limiter, Key("c", OtherPrivateAddress)));
        Assert.True(await MayTryAsync(limiter, Key("c", PublicAddress)));
    }

    /// <summary>
    /// Each address had its own limit, so a shopper who reaches the site through two proxies, or from two computers of an
    /// office, isn't held to one limit for both.
    /// </summary>
    [Fact]
    public async Task AShopperWithTwoPrivateAddresses_CountsAtEach()
    {
        // Arrange
        var limiter = CreateLimiter(own: 2, shared: 10);

        // Act
        await FailAsync(limiter, Key("a"), 2);

        // Assert
        Assert.False(await MayTryAsync(limiter, Key("a")));
        Assert.True(await MayTryAsync(limiter, Key("a", OtherPrivateAddress)));
    }

    [Fact]
    public async Task AskingWhetherAShopperMayTry_CountsNothing()
    {
        // Arrange
        var limiter = CreateLimiter(own: 1, shared: 1);

        // Act
        for (var i = 0; i < 5; i++)
        {
            Assert.True(await MayTryAsync(limiter, Key("a")));
        }

        // Assert
        Assert.Equal(1, (await limiter.PeekAsync("shared", UnappliedProxy, TestContext.Current.CancellationToken)).Remaining);
    }

    /// <summary>
    /// A shopper over their own limit takes nothing from the others, and one the others keep out loses nothing of their own.
    /// </summary>
    [Fact]
    public async Task ARefusedAttempt_TakesNothingFromTheOtherLimit()
    {
        // Arrange
        var limiter = CreateLimiter(own: 2, shared: 3);
        var token = TestContext.Current.CancellationToken;

        // Act
        var ana = new List<bool>();

        for (var i = 0; i < 4; i++)
        {
            ana.Add((await limiter.AcquireForShopperAndSharedNetworkAsync("own", "shared", Key("a"), token)).Allowed);
        }

        var ben = (await limiter.AcquireForShopperAndSharedNetworkAsync("own", "shared", Key("b"), token)).Allowed;
        var cleo = (await limiter.AcquireForShopperAndSharedNetworkAsync("own", "shared", Key("c"), token)).Allowed;

        // Assert
        Assert.Equal([true, true, false, false], ana);
        Assert.True(ben);
        Assert.False(cleo);
        Assert.Equal(2, (await limiter.PeekAsync("own", Key("c"), token)).Remaining);
    }

    /// <summary>
    /// Attempts sent together count for the network only as often as the shopper's own limit lets them through, so one who
    /// sends many at once doesn't use up the others'.
    /// </summary>
    [Fact]
    public async Task AttemptsSentTogether_TakeNoMoreFromTheNetwork_ThanTheShopperMayMake()
    {
        // Arrange
        var limiter = new Mock<IAttemptLimiter>();
        var counts = new Dictionary<(string Policy, string Key), int>();
        var asked = new TaskCompletionSource();
        var waiting = 0;

        // Everybody asks before anybody is counted.
        limiter.Setup(value => value.PeekAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, string _, CancellationToken _) =>
            {
                if (Interlocked.Increment(ref waiting) == 30)
                {
                    asked.SetResult();
                }

                await asked.Task;

                return new AttemptLimitResult(true, 1, TimeSpan.Zero);
            });
        limiter.Setup(value => value.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string policy, string key, CancellationToken _) =>
            {
                lock (counts)
                {
                    var count = counts.GetValueOrDefault((policy, key));
                    var allowed = count < (policy == "own" ? 5 : 100);
                    counts[(policy, key)] = allowed ? count + 1 : count;

                    return Task.FromResult(new AttemptLimitResult(allowed, 0, TimeSpan.Zero));
                }
            });

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", Key("a"), TestContext.Current.CancellationToken)));

        // Assert
        Assert.Equal(5, results.Count(result => result.Allowed));
        Assert.Equal(5, counts[("shared", UnappliedProxy)]);
    }

    /// <summary>
    /// The network's window can end between the question and the count. The attempt is then counted once for it and once for
    /// the shopper, as any other.
    /// </summary>
    [Fact]
    public async Task AnAttempt_WhoseNetworksWindowJustEnded_CountsOnce()
    {
        // Arrange
        var limiter = new Mock<IAttemptLimiter>();
        limiter.Setup(value => value.PeekAsync("shared", UnappliedProxy, It.IsAny<CancellationToken>())).ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMilliseconds(1)));
        limiter.Setup(value => value.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new AttemptLimitResult(true, 1, TimeSpan.Zero));

        // Act
        var result = await limiter.Object.AcquireForShopperAndSharedNetworkAsync("own", "shared", Key("a"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Allowed);
        limiter.Verify(value => value.AcquireAsync("own", Key("a"), It.IsAny<CancellationToken>()), Times.Once);
        limiter.Verify(value => value.AcquireAsync("shared", UnappliedProxy, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ACallerWithoutAKey_IsNotLetThroughUncounted(string key)
    {
        var limiter = CreateLimiter(own: 1, shared: 1);
        var token = TestContext.Current.CancellationToken;

        await Assert.ThrowsAnyAsync<ArgumentException>(() => limiter.AcquireForShopperAndSharedNetworkAsync("own", "shared", key, token));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => limiter.PeekForShopperAndSharedNetworkAsync("own", "shared", key, token));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => limiter.RecordFailureForShopperAndSharedNetworkAsync("own", "shared", key, token));
    }

    /// <summary>
    /// The tries of one network wait for each other, whatever checkout they are for: sent together from many checkouts they
    /// would otherwise all pass the question before any failure is counted.
    /// </summary>
    [Fact]
    public async Task TheTriesOfASharedNetwork_WaitForEachOther()
    {
        // Arrange
        var locks = new LocalLock(NullLogger<LocalLock>.Instance);
        var limiter = CreateLimiter(own: 10, shared: 5);
        var tries = 0;

        // Act: thirty tries at once, each for a checkout of its own.
        await Task.WhenAll(Enumerable.Range(0, 30).Select(async i =>
        {
            var key = Key("checkout-" + i);
            var (locker, locked) = await locks.TryAcquireAttemptLockAsync("own", key);
            Assert.True(locked);

            await using (locker)
            {
                if (await MayTryAsync(limiter, key))
                {
                    Interlocked.Increment(ref tries);
                    await Task.Yield();
                    await FailAsync(limiter, key, 1);
                }
            }
        }));

        // Assert
        Assert.Equal(5, tries);
    }

    private static string Key(string shopper, string address = UnappliedProxy)
        => ClientNetworkKey.ForShopperOrSharedNetwork(Create(address), shopper);

    private static async Task<bool> MayTryAsync(IAttemptLimiter limiter, string key)
        => (await limiter.PeekForShopperAndSharedNetworkAsync("own", "shared", key, TestContext.Current.CancellationToken)).Allowed;

    private static async Task FailAsync(IAttemptLimiter limiter, string key, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await limiter.RecordFailureForShopperAndSharedNetworkAsync("own", "shared", key, TestContext.Current.CancellationToken);
        }
    }

    private static DistributedAttemptLimiter CreateLimiter(int own, int shared)
    {
        var options = new AttemptLimitOptions();
        options.AddPolicy("own", own, TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(10));
        options.AddPolicy("shared", shared, TimeSpan.FromMinutes(10));

        return LimitedRequests.CreateLimiter(Options.Create(options));
    }
}
