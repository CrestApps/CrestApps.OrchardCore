using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Numbering;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using YesSql;
using YesSql.Provider.Sqlite;

namespace CrestApps.OrchardCore.Tests.Core.Numbering;

/// <summary>
/// The shared number sequence runs against a real store, because what matters is what the next issuer reads back after
/// the last one saved.
/// </summary>
public sealed class NumberSequenceTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-sequence-{Guid.NewGuid():N}.db");
    private readonly IDistributedLock _locks = new LocalLock(NullLogger<LocalLock>.Instance);
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));

        await _store.InitializeAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task NextAsync_IssuesNumbersInOrder_FromTheFirstNumber_PerSeries()
    {
        // Act
        var orders = new List<long>();

        for (var i = 0; i < 3; i++)
        {
            orders.Add(await NextAsync("Orders", new NumberSequenceOptions { FirstNumber = 1001 }));
        }

        var visits = await NextAsync("Visits");

        // Assert
        Assert.Equal([1001, 1002, 1003], orders);
        Assert.Equal(1, visits);
    }

    [Fact]
    public async Task NextAsync_SeedsANewSeriesFromTheHighestNumberInUse_Once()
    {
        // Arrange
        var seedCalls = 0;
        var options = new NumberSequenceOptions
        {
            SeedAsync = _ =>
            {
                seedCalls++;

                return Task.FromResult(41L);
            },
        };

        // Act
        var first = await NextAsync("WorkOrders", options);
        var second = await NextAsync("WorkOrders", options);

        // Assert
        Assert.Equal(42, first);
        Assert.Equal(43, second);
        Assert.Equal(1, seedCalls);
    }

    [Fact]
    public async Task NextAsync_NeverStartsBelowTheFirstNumber_WhenTheSeedIsLower()
    {
        // Act
        var number = await NextAsync("Returns", new NumberSequenceOptions { FirstNumber = 1001, SeedAsync = _ => Task.FromResult(7L) });

        // Assert
        Assert.Equal(1001, number);
    }

    [Fact]
    public async Task NextAsync_InOneUnitOfWork_IssuesConsecutiveNumbers()
    {
        // Arrange
        await using var session = _store.CreateSession();
        await using var sequence = new DocumentNumberSequence(session, _locks);

        // Act
        var first = await sequence.NextAsync("Batch", cancellationToken: TestContext.Current.CancellationToken);
        var second = await sequence.NextAsync("Batch", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, first);
        Assert.Equal(2, second);
    }

    [Fact]
    public async Task NextAsync_FromConcurrentUnitsOfWork_NeverIssuesANumberTwice()
    {
        // Arrange
        // Twenty issuers queue for one lock and each does SQLite work while it holds it. The sequence waits only ten
        // seconds for the lock, so on a loaded CI runner the last issuers could time out. This test is about no number
        // being issued twice, not about how long the queue takes, so the issuers wait as long as they need to.
        var patientLocks = new PatientLock(_locks);

        // Act
        var numbers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => NextAsync("Concurrent", locks: patientLocks))));

        // Assert
        Assert.Equal(20, numbers.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 20).Select(number => (long)number), numbers.Order());
    }

    [Fact]
    public async Task NextAsync_WithAPrefix_FormatsTheNumberWithItsDigits()
    {
        // Arrange
        await using var session = _store.CreateSession();
        await using var numberSequence = new DocumentNumberSequence(session, _locks);
        INumberSequence sequence = numberSequence;

        // Act
        var number = await sequence.NextAsync("Visits", "V-", 6, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("V-000001", number);
    }

    [Fact]
    public async Task SetNextAsync_OnASeriesInUse_MakesTheNextNumberTheOneGiven()
    {
        // Arrange
        await NextAsync("Checks");

        // Act
        await SetNextAsync("Checks", 5001);

        // Assert
        Assert.Equal(5001, await NextAsync("Checks"));
        Assert.Equal(5002, await NextAsync("Checks"));
    }

    [Fact]
    public async Task SetNextAsync_OnANewSeries_StartsItThere_WhateverItsOptionsSay()
    {
        // Act
        await SetNextAsync("NewStock", 300);

        // Assert
        Assert.Equal(300, await NextAsync("NewStock", new NumberSequenceOptions { FirstNumber = 1001 }));
    }

    [Fact]
    public async Task SetNextAsync_BelowOne_Throws()
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => SetNextAsync("Checks", 0));
    }

    [Fact]
    public async Task GetLastAsync_ReturnsTheLastNumberIssued_AndNothingForANewSeries()
    {
        // Arrange
        await NextAsync("Stubs", new NumberSequenceOptions { FirstNumber = 10 });
        await NextAsync("Stubs");

        await using var session = _store.CreateSession();
        await using var sequence = new DocumentNumberSequence(session, _locks);

        // Act
        var last = await sequence.GetLastAsync("Stubs", TestContext.Current.CancellationToken);
        var none = await sequence.GetLastAsync("Unused", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(11, last);
        Assert.Null(none);
    }

    private async Task SetNextAsync(string series, long next)
    {
        await using var session = _store.CreateSession();
        await using var sequence = new DocumentNumberSequence(session, _locks);

        await sequence.SetNextAsync(series, next, TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<long> NextAsync(string series, NumberSequenceOptions options = null, IDistributedLock locks = null)
    {
        // Each number is issued by its own unit of work, as each order is: the session is saved, then the scope that
        // owns the sequence ends and lets the next issuer in.
        await using var session = _store.CreateSession();
        await using var sequence = new DocumentNumberSequence(session, locks ?? _locks);

        var number = await sequence.NextAsync(series, options, TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return number;
    }

    /// <summary>
    /// Hands every request to the inner lock but waits for it as long as it takes, whatever timeout the caller asked for.
    /// </summary>
    private sealed class PatientLock : IDistributedLock
    {
        private static readonly TimeSpan _wait = TimeSpan.FromMinutes(5);

        private readonly IDistributedLock _inner;

        public PatientLock(IDistributedLock inner)
        {
            _inner = inner;
        }

        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => _inner.AcquireLockAsync(key, expiration);

        public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
            => _inner.TryAcquireLockAsync(key, _wait, expiration);

        public Task<bool> IsLockAcquiredAsync(string key)
            => _inner.IsLockAcquiredAsync(key);
    }
}
