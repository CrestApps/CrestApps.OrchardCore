using System.Net;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Services;
using CrestApps.OrchardCore.Tests.DataConnectors;
using Microsoft.Extensions.Options;
using Npgsql;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.Modules.AI.DataSources;

/// <summary>
/// The pools a tenant's PostgreSQL reads share: one for each connection string and checked address, disposed once nobody
/// used it for a while, and never without the checks a read makes first.
/// </summary>
public sealed class PostgreSQLConnectionPoolsTests : IDisposable
{
    private const string ConnectionString = "Host=db.example.com;Username=reader;Password=secret";

    private readonly FixedClock _clock = new();
    private readonly PostgreSQLConnectionPools _pools;
    private IPAddress _answer = IPAddress.Parse("203.0.113.10");

    public PostgreSQLConnectionPoolsTests()
    {
        _pools = new PostgreSQLConnectionPools(_clock);
    }

    public void Dispose()
        => _pools.Dispose();

    [Fact]
    public async Task TheSameConnectionString_ToTheSameAddress_GetsTheSamePool()
    {
        // Act
        var first = await RentAndReturnAsync(ConnectionString);
        var second = await RentAndReturnAsync(ConnectionString);

        // Assert
        Assert.Same(first, second);
    }

    [Theory]
    [InlineData("Host=db.example.com;Username=reader;Password=other", "203.0.113.10")]
    [InlineData("Host=db2.example.com;Username=reader;Password=secret", "203.0.113.10")]
    [InlineData(ConnectionString, "203.0.113.11")]
    public async Task AnotherPassword_NameOrAddress_GetsAnotherPool(string connectionString, string address)
    {
        // Arrange
        var first = await RentAndReturnAsync(ConnectionString);
        _answer = IPAddress.Parse(address);

        // Act
        var second = await RentAndReturnAsync(connectionString);

        // Assert
        Assert.NotSame(first, second);
        Assert.Equal(address, new NpgsqlConnectionStringBuilder(second.ConnectionString).Host);
    }

    [Fact]
    public async Task AServerThatMovesToTheSiteOwnNetwork_IsRefused_AlthoughItsPoolIsStillThere()
    {
        // Arrange
        await RentAndReturnAsync(ConnectionString);
        _answer = IPAddress.Parse("10.0.0.9");

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => RentAndReturnAsync(ConnectionString));

        // Assert
        Assert.Equal(PostgreSQLConnectionGuard.OwnNetworkError, exception.Message);
    }

    [Fact]
    public async Task APoolNobodyRentsForAWhile_IsDisposed_AndMadeAgainWhenItIsNeeded()
    {
        // Arrange
        var first = await RentAndReturnAsync(ConnectionString);
        _clock.UtcNow += PostgreSQLConnectionPools.IdleTime + TimeSpan.FromSeconds(1);

        // Act: another data source is read.
        await RentAndReturnAsync("Host=db.example.com;Username=other;Password=secret");

        // Assert
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await first.OpenConnectionAsync(TestContext.Current.CancellationToken));
        Assert.NotSame(first, await RentAndReturnAsync(ConnectionString));
    }

    [Fact]
    public async Task APoolAReadStillUses_IsNeverDisposed_HoweverLongTheReadTakes()
    {
        // Arrange
        using var reading = await RentAsync(ConnectionString);
        _clock.UtcNow += PostgreSQLConnectionPools.IdleTime * 10;

        // Act
        await RentAndReturnAsync("Host=db.example.com;Username=other;Password=secret");

        // Assert
        Assert.Same(reading.DataSource, await RentAndReturnAsync(ConnectionString));
    }

    [Fact]
    public async Task ARentalReturnedTwice_CountsOnce()
    {
        // Arrange: two reads share the pool, and one of them ends twice.
        var ended = await RentAsync(ConnectionString);
        using var reading = await RentAsync(ConnectionString);
        ended.Dispose();
        ended.Dispose();
        _clock.UtcNow += PostgreSQLConnectionPools.IdleTime * 2;

        // Act
        await RentAndReturnAsync("Host=db.example.com;Username=other;Password=secret");

        // Assert
        Assert.Same(reading.DataSource, await RentAndReturnAsync(ConnectionString));
    }

    [Theory]
    [InlineData("", 60)]
    [InlineData(";Connection Idle Lifetime=300", 300)]
    [InlineData(";ConnectionIdleLifetime=20", 20)]
    [InlineData(";Connection Pruning Interval=90", 300)]
    public async Task AnIdleConnection_ClosesAfterAMinute_UnlessTheConnectionStringSaysOtherwise(string setting, int seconds)
    {
        // Act: the longer it stays open, the more of them the tenants of a host hold on a server they share.
        var pool = await RentAndReturnAsync(ConnectionString + setting);

        // Assert
        Assert.Equal(seconds, new NpgsqlConnectionStringBuilder(pool.ConnectionString).ConnectionIdleLifetime);
    }

    [Fact]
    public void TheKey_HoldsNoPassword()
        => Assert.DoesNotContain("secret", PostgreSQLConnectionPools.GetKey(ConnectionString), StringComparison.OrdinalIgnoreCase);

    // A read checks the connection string and the server's address, and only then rents, as the source handler does.
    private async Task<PostgreSQLConnectionPools.Rental> RentAsync(string connectionString)
    {
        var guard = new PostgreSQLConnectionGuard(
            new ShellSettings { Name = "Customer1" },
            Options.Create(new PostgreSQLSharedConnectionOptions()),
            Options.Create(new AIEgressOptions()),
            hostEnvironment: null,
            (_, _) => Task.FromResult<IPAddress[]>([_answer]));
        var server = await guard.CheckAsync(connectionString, TestContext.Current.CancellationToken);

        return _pools.Rent(PostgreSQLConnectionPools.GetKey(connectionString, server), () => guard.CreateDataSource(server));
    }

    private async Task<NpgsqlDataSource> RentAndReturnAsync(string connectionString)
    {
        using var rental = await RentAsync(connectionString);

        return rental.DataSource;
    }
}
