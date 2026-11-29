using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Core.Security;

public sealed class SecretAttemptLimiterTests
{
    private const string Scope = "Tests:Secret";

    private static readonly DateTime _now = new(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task RecordFailureAsync_WrongTriesSentTogether_AllCount()
    {
        // Arrange: reads take a moment, so tries sent together all read before any of them writes.
        var limiter = Create(new SlowReadDistributedCache());
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        await Task.WhenAll(Enumerable.Range(0, SecretAttemptLimiter.MaxFailures).Select(_ => Task.Run(() => limiter.RecordFailureAsync(Scope, "owner", "ip:1", cancellationToken), cancellationToken)));

        // Assert
        Assert.True(await limiter.IsLockedOutAsync(Scope, "owner", "ip:1", cancellationToken));
    }

    [Fact]
    public async Task TryBeginAttemptAsync_TriesSentTogether_LetNoMoreThanTheLimitThrough()
    {
        // Arrange
        var limiter = Create(new SlowReadDistributedCache());
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        var begun = await Task.WhenAll(Enumerable.Range(0, SecretAttemptLimiter.MaxFailures * 3).Select(_ => Task.Run(() => limiter.TryBeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken), cancellationToken)));

        // Assert
        Assert.Equal(SecretAttemptLimiter.MaxFailures, begun.Count(allowed => allowed));
        Assert.True(await limiter.IsLockedOutAsync(Scope, "owner", "ip:1", cancellationToken));
    }

    [Fact]
    public async Task ALockThatCannotBeTaken_FailsClosed()
    {
        // Arrange: the counting lock stays busy.
        var busy = new Mock<IDistributedLock>();
        busy.Setup(locks => locks.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>())).ReturnsAsync((null, false));
        var limiter = new SecretAttemptLimiter(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())), busy.Object, Mock.Of<IClock>(clock => clock.UtcNow == _now));
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        var begun = await limiter.TryBeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);
        var lockedByFailure = await limiter.RecordFailureAsync(Scope, "owner", "ip:2", cancellationToken);

        // Assert
        Assert.False(begun);
        Assert.True(lockedByFailure);
        Assert.True(await limiter.IsLockedOutAsync(Scope, "owner", "ip:2", cancellationToken));
    }

    /// <summary>
    /// Creates a limiter on a cache, with Orchard Core's in-process lock and a fixed clock.
    /// </summary>
    /// <param name="cache">The cache.</param>
    /// <returns>The limiter.</returns>
    internal static SecretAttemptLimiter Create(IDistributedCache cache)
        => new(cache, new LocalLock(NullLogger<LocalLock>.Instance), Mock.Of<IClock>(clock => clock.UtcNow == _now));
}
