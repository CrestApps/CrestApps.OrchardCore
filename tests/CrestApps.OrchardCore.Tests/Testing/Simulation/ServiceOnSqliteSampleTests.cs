using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.Data.Sqlite;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// Sample 2 of the kit's guide: a service with a real SQLite store, Orchard Core's clock and its distributed lock, used by
/// two people at once. It shows how real services run in a simulation without a site.
/// </summary>
public sealed class ServiceOnSqliteSampleTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"simulation-sample-{Guid.NewGuid():N}.db");

    public async ValueTask InitializeAsync()
        => await ExecuteAsync("CREATE TABLE Seat (Id INTEGER PRIMARY KEY, TakenBy TEXT, TakenUtc TEXT); CREATE TABLE Ticket (SeatId INTEGER, Person TEXT);");

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoPeople_OneSeat_OneTicket_OnlyBecauseOfTheLock(bool usesLock)
    {
        // Arrange
        var isSoldTwice = false;

        // Act
        for (var seed = 0UL; seed < 20; seed++)
        {
            await ExecuteAsync("DELETE FROM Ticket; DELETE FROM Seat; INSERT INTO Seat (Id) VALUES (1);");
            var queue = new SimulationQueue(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
            var locks = new SimulatedDistributedLock(queue.Clock);
            var scheduler = new SimulationScheduler(new SimulationRandom(new SimulationSeed(seed)), queue, new SimulationSchedulerOptions { BlockedAfter = TimeSpan.FromMilliseconds(100) });

            foreach (var person in new[] { "Ada", "Ben" })
            {
                scheduler.Add(person, _ => new SeatService(_path, usesLock ? locks : null, new SimulationClock(queue.Clock)).BuyAsync(1, person));
            }

            await scheduler.RunAsync(TestContext.Current.CancellationToken);
            isSoldTwice |= await CountTicketsAsync() > 1;
        }

        // Assert
        Assert.Equal(!usesLock, isSoldTwice);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_path}");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqliteCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<long> CountTicketsAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={_path}");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqliteCommand("SELECT COUNT(*) FROM Ticket", connection);

        return (long)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private sealed class SeatService(string path, IDistributedLock distributedLock, IClock clock)
    {
        public async Task BuyAsync(int seatId, string person)
        {
            if (distributedLock is null)
            {
                await BuyUnlockedAsync(seatId, person);

                return;
            }

            var (locker, locked) = await distributedLock.TryAcquireLockAsync($"seat-{seatId}", TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));

            if (locked)
            {
                await using (locker)
                {
                    await BuyUnlockedAsync(seatId, person);
                }
            }
        }

        private async Task BuyUnlockedAsync(int seatId, string person)
        {
            await SimulationActor.YieldAsync("read the seat");
            await using var connection = new SqliteConnection($"Data Source={path}");
            await connection.OpenAsync();
            await using var read = new SqliteCommand("SELECT TakenBy FROM Seat WHERE Id = @id", connection);
            read.Parameters.AddWithValue("@id", seatId);

            if (await read.ExecuteScalarAsync() is string)
            {
                return;
            }

            await SimulationActor.YieldAsync("take the seat");
            await using var write = new SqliteCommand("UPDATE Seat SET TakenBy = @person, TakenUtc = @utc WHERE Id = @id; INSERT INTO Ticket (SeatId, Person) VALUES (@id, @person);", connection);
            write.Parameters.AddWithValue("@id", seatId);
            write.Parameters.AddWithValue("@person", person);
            write.Parameters.AddWithValue("@utc", clock.UtcNow);
            await write.ExecuteNonQueryAsync();
        }
    }
}
