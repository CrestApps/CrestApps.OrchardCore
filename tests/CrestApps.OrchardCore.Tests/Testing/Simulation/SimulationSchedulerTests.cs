using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// Actors that do something at the same moment are run one at a time, in an order that can be repeated.
/// </summary>
public sealed class SimulationSchedulerTests
{
    [Fact]
    public async Task TwoActors_OnAnUnprotectedCounter_LoseAnUpdate_ForTheSameSeedsEveryTime()
    {
        // Act
        var first = await FindLosingSeedsAsync();
        var second = await FindLosingSeedsAsync();

        // Assert
        Assert.NotEmpty(first);
        Assert.NotEqual(100, first.Count);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task OneScenario_GivesOneTrace_AThousandTimes()
    {
        // Arrange
        var expected = await RunCounterAsync(new SimulationScheduler(new SimulationRandom(new SimulationSeed(5))));

        // Act
        for (var run = 0; run < 1_000; run++)
        {
            var again = await RunCounterAsync(new SimulationScheduler(new SimulationRandom(new SimulationSeed(5))));

            // Assert
            Assert.Equal(expected.Steps, again.Steps);
        }

        var replayed = await RunCounterAsync(new SimulationScheduler(expected.Steps));
        Assert.Equal(expected, replayed, (one, other) => one.Count == other.Count && one.Steps.SequenceEqual(other.Steps));
    }

    [Fact]
    public async Task AnActorThatWaitsForAnother_DoesntStopTheRun()
    {
        // Arrange: the second actor waits for the semaphore, which the scheduler can't see.
        using var semaphore = new SemaphoreSlim(1);
        var scheduler = new SimulationScheduler(
            [new("first", "start"), new("second", "start", IsBlocked: true), new("first", "holding")],
            options: new SimulationSchedulerOptions { BlockedAfter = TimeSpan.FromMilliseconds(50) });
        var order = new List<string>();

        foreach (var name in new[] { "first", "second" })
        {
            scheduler.Add(name, async cancellationToken =>
            {
                await semaphore.WaitAsync(cancellationToken);
                await SimulationActor.YieldAsync("holding");
                order.Add(name);
                semaphore.Release();
            });
        }

        // Act
        await scheduler.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["first", "second"], order);
        Assert.True(scheduler.Steps[1].IsBlocked);
    }

    [Fact]
    public async Task AnActorThatNeverEnds_FailsTheRun_AndIsNamed()
    {
        // Arrange
        var endless = new SimulationScheduler(new SimulationRandom(new SimulationSeed(1)), options: new SimulationSchedulerOptions { MaximumSteps = 50 });
        endless.Add("sweep", async _ =>
        {
            while (true)
            {
                await SimulationActor.YieldAsync("next page");
            }
        });
        var stuck = new SimulationScheduler(
            new SimulationRandom(new SimulationSeed(1)),
            options: new SimulationSchedulerOptions { BlockedAfter = TimeSpan.FromMilliseconds(20), StuckAfter = TimeSpan.FromMilliseconds(100) });
        stuck.Add("notice", async _ =>
        {
            await SimulationActor.YieldAsync("before the lock");
            await new TaskCompletionSource().Task;
        });

        // Act
        var never = await Assert.ThrowsAsync<SimulationStuckException>(() => endless.RunAsync(TestContext.Current.CancellationToken));
        var waits = await Assert.ThrowsAsync<SimulationStuckException>(() => stuck.RunAsync(TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("'sweep' after 'next page'", never.Message, StringComparison.Ordinal);
        Assert.Contains("'notice' after 'before the lock'", waits.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALock_IsWaitedFor_AndExpiresByTheVirtualClock()
    {
        // Arrange: the first server dies while it holds the lock for a minute.
        var queue = new SimulationQueue(DateTimeOffset.UnixEpoch);
        var locks = new SimulatedDistributedLock(queue.Clock);
        var scheduler = new SimulationScheduler([new("dies", "start"), new("dies", "lock:order")], queue, new SimulationSchedulerOptions { BlockedAfter = TimeSpan.FromMilliseconds(50) });
        DateTimeOffset? takenAt = null;
        var isImpatientLocked = true;
        scheduler.Add("dies", async _ => await locks.TryAcquireLockAsync("order", TimeSpan.Zero, TimeSpan.FromMinutes(1)));
        scheduler.Add("waits", async _ =>
        {
            var (locker, locked) = await locks.TryAcquireLockAsync("order", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1));
            takenAt = locked ? queue.Clock.GetUtcNow() : null;
            await locker.DisposeAsync();
        });
        scheduler.Add("impatient", async _ => isImpatientLocked = (await locks.TryAcquireLockAsync("order", TimeSpan.FromSeconds(1))).locked);

        // Act
        await scheduler.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.False(isImpatientLocked);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddMinutes(1), takenAt);
        Assert.Empty(locks.HeldKeys);
    }

    private static async Task<List<ulong>> FindLosingSeedsAsync()
    {
        var losing = new List<ulong>();

        for (var seed = 0UL; seed < 100; seed++)
        {
            if ((await RunCounterAsync(new SimulationScheduler(new SimulationRandom(new SimulationSeed(seed))))).Count < 2)
            {
                losing.Add(seed);
            }
        }

        return losing;
    }

    private static async Task<(int Count, IReadOnlyList<ScheduleStep> Steps)> RunCounterAsync(SimulationScheduler scheduler)
    {
        var count = 0;

        foreach (var name in new[] { "first", "second" })
        {
            scheduler.Add(name, async _ =>
            {
                await SimulationActor.YieldAsync("read");
                var read = count;
                await SimulationActor.YieldAsync("write");
                count = read + 1;
            });
        }

        await scheduler.RunAsync(TestContext.Current.CancellationToken);

        return (count, scheduler.Steps);
    }
}
