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
    public async Task BeginAttemptAsync_TriesSentTogether_LetNoMoreThanTheLimitThrough_AndLockNobodyOut()
    {
        // Arrange
        var limiter = Create(new SlowReadDistributedCache());
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act: none of them has ended, so none is a confirmed wrong try.
        var begun = await Task.WhenAll(Enumerable.Range(0, SecretAttemptLimiter.MaxFailures * 3).Select(_ => Task.Run(() => limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken), cancellationToken)));

        // Assert
        Assert.Equal(SecretAttemptLimiter.MaxFailures, begun.Count(attempt => attempt.IsAllowed));
        Assert.All(begun.Where(attempt => !attempt.IsAllowed), attempt => Assert.Equal(SecretAttemptStatus.Busy, attempt.Status));
        Assert.False(await limiter.IsLockedOutAsync(Scope, "owner", "ip:1", cancellationToken));
    }

    [Fact]
    public async Task EndAttemptAsync_OnlyConfirmedWrongTriesLockOut()
    {
        // Arrange
        var limiter = Create(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act: four wrong tries, then a right one while the cap is full, then five wrong ones.
        for (var i = 0; i < SecretAttemptLimiter.MaxFailures - 1; i++)
        {
            await limiter.EndAttemptAsync(Scope, "owner", "ip:1", await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken), succeeded: false, cancellationToken);
        }

        var fifth = await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);
        var sixthWhileFull = await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);
        await limiter.EndAttemptAsync(Scope, "owner", "ip:1", fifth, succeeded: true, cancellationToken);
        var lockedAfterRight = await limiter.IsLockedOutAsync(Scope, "owner", "ip:1", cancellationToken);

        for (var i = 0; i < SecretAttemptLimiter.MaxFailures; i++)
        {
            await limiter.EndAttemptAsync(Scope, "owner", "ip:1", await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken), succeeded: false, cancellationToken);
        }

        var afterFiveWrong = await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);

        // Assert
        Assert.True(fifth.IsAllowed);
        Assert.Equal(SecretAttemptStatus.Busy, sixthWhileFull.Status);
        Assert.False(lockedAfterRight);
        Assert.Equal(SecretAttemptStatus.LockedOut, afterFiveWrong.Status);
        Assert.True(await limiter.IsLockedOutAsync(Scope, "owner", "ip:1", cancellationToken));
    }

    [Fact]
    public async Task BeginAttemptAsync_ATryNeverEnded_IsForgottenAfterItsExpiry()
    {
        // Arrange: five requests began a try and died before ending it.
        var now = _now;
        var clock = new Mock<IClock>();
        clock.SetupGet(item => item.UtcNow).Returns(() => now);
        var limiter = new SecretAttemptLimiter(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())), new LocalLock(NullLogger<LocalLock>.Instance), clock.Object);
        var cancellationToken = TestContext.Current.CancellationToken;

        for (var i = 0; i < SecretAttemptLimiter.MaxFailures; i++)
        {
            await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);
        }

        // Act
        var meanwhile = await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);
        now += SecretAttemptLimiter.InFlightExpiry + TimeSpan.FromSeconds(1);
        var later = await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);

        // Assert
        Assert.Equal(SecretAttemptStatus.Busy, meanwhile.Status);
        Assert.True(later.IsAllowed);
    }

    [Fact]
    public async Task ALockThatCannotBeTaken_IsBusyForATry_AndLocksOutAWrongOne()
    {
        // Arrange: the counting lock stays busy.
        var busy = new Mock<IDistributedLock>();
        busy.Setup(locks => locks.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>())).ReturnsAsync((null, false));
        var limiter = new SecretAttemptLimiter(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())), busy.Object, Mock.Of<IClock>(clock => clock.UtcNow == _now));
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        var begun = await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);
        var lockedByFailure = await limiter.RecordFailureAsync(Scope, "owner", "ip:2", cancellationToken);
        var lockedByEnd = await limiter.EndAttemptAsync(Scope, "owner", "ip:3", new SecretAttempt(SecretAttemptStatus.Allowed, "try"), succeeded: false, cancellationToken);

        // Assert
        Assert.Equal(SecretAttemptStatus.Busy, begun.Status);
        Assert.False(await limiter.IsLockedOutAsync(Scope, "owner", "ip:1", cancellationToken));
        Assert.True(lockedByFailure);
        Assert.True(lockedByEnd);
        Assert.True(await limiter.IsLockedOutAsync(Scope, "owner", "ip:2", cancellationToken));
    }

    [Fact]
    public async Task EndAttemptAsync_ALockBusyOnlyAMoment_CountsTheWrongTryWithoutLockingOut()
    {
        // Arrange: the counting lock is busy once, as during a burst of tries from one address, then free.
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var limiter = new SecretAttemptLimiter(cache, new BusyOnceLock(), Mock.Of<IClock>(clock => clock.UtcNow == _now));
        var cancellationToken = TestContext.Current.CancellationToken;
        var begun = await limiter.BeginAttemptAsync(Scope, "owner", "ip:1", cancellationToken);

        // Act: one typo.
        var lockedOut = await limiter.EndAttemptAsync(Scope, "owner", "ip:1", begun, succeeded: false, cancellationToken);

        // Assert: the try counted, and nobody behind the address is locked out for one typo.
        Assert.True(begun.IsAllowed);
        Assert.False(lockedOut);
        Assert.False(await limiter.IsLockedOutAsync(Scope, "owner", "ip:1", cancellationToken));
    }

    /// <summary>
    /// A lock that is free for the first call, busy for the second, and free after that.
    /// </summary>
    private sealed class BusyOnceLock : IDistributedLock
    {
        private readonly LocalLock _inner = new(NullLogger<LocalLock>.Instance);
        private int _calls;

        public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
            => Interlocked.Increment(ref _calls) == 2
                ? Task.FromResult<(ILocker, bool)>((null, false))
                : _inner.TryAcquireLockAsync(key, timeout, expiration);

        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => _inner.AcquireLockAsync(key, expiration);

        public Task<bool> IsLockAcquiredAsync(string key)
            => _inner.IsLockAcquiredAsync(key);
    }

    /// <summary>
    /// Creates a limiter on a cache, with Orchard Core's in-process lock and a fixed clock.
    /// </summary>
    /// <param name="cache">The cache.</param>
    /// <returns>The limiter.</returns>
    internal static SecretAttemptLimiter Create(IDistributedCache cache)
        => new(cache, new LocalLock(NullLogger<LocalLock>.Instance), Mock.Of<IClock>(clock => clock.UtcNow == _now));
}
