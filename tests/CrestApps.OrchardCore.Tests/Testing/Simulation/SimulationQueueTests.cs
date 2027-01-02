using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// Time moves only when the queue moves it, and what happens at one moment happens in the order it was asked for.
/// </summary>
public sealed class SimulationQueueTests
{
    private static readonly DateTimeOffset _start = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Events_RunByTime_ThenByOrderOfEntry()
    {
        // Arrange
        var queue = new SimulationQueue(_start);
        var ran = new List<string>();
        queue.Schedule(TimeSpan.FromHours(2), "last", () => ran.Add("last"));
        queue.Schedule(TimeSpan.FromHours(1), "first", () =>
        {
            ran.Add("first");
            queue.Schedule(TimeSpan.Zero, "third", () => ran.Add("third"));
        });
        queue.Schedule(TimeSpan.FromHours(1), "second", () => ran.Add("second"));
        queue.Schedule(TimeSpan.FromHours(1), "never", () => ran.Add("never")).Cancel();

        // Act
        var count = await queue.RunUntilAsync(_start.AddHours(1), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, count);
        Assert.Equal(["first", "second", "third"], ran);
        Assert.Equal(_start.AddHours(2), queue.NextAt);
        Assert.Equal(_start.AddHours(1), queue.Clock.GetUtcNow());
    }

    [Fact]
    public async Task TheClock_SaysWhetherAnythingWaitsForIt()
    {
        // Arrange
        var queue = new SimulationQueue(_start);
        using var timer = queue.Clock.CreateTimer(_ => { }, null, TimeSpan.FromDays(1), Timeout.InfiniteTimeSpan);

        // Act
        var before = queue.Clock.WaitingCount;
        var delay = new TaskCompletionSource().Task.WaitAsync(TimeSpan.FromSeconds(1), queue.Clock, TestContext.Current.CancellationToken);
        var during = queue.Clock.WaitingCount;
        await queue.RunUntilAsync(_start.AddSeconds(1), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<TimeoutException>(() => delay);

        // Assert
        Assert.Equal([0, 1, 0], [before, during, queue.Clock.WaitingCount]);
    }

    [Fact]
    public async Task ALockWithoutAnEnd_IsHeldUntilItIsReleased()
    {
        // Arrange
        var queue = new SimulationQueue(_start);
        var locks = new SimulatedDistributedLock(queue.Clock);
        var (locker, isTaken) = await locks.TryAcquireLockAsync("job", TimeSpan.Zero, TimeSpan.MaxValue);

        // Act
        queue.Schedule(TimeSpan.FromDays(365), "a year later", () => { });
        await queue.RunUntilAsync(_start.AddDays(365), TestContext.Current.CancellationToken);
        var held = locks.HeldKeys.ToArray();
        await locker.DisposeAsync();

        // Assert
        Assert.True(isTaken);
        Assert.Equal(["job"], held);
        Assert.Empty(locks.HeldKeys);
    }

    [Fact]
    public async Task ADelayOfAWeek_TakesNoTime_AndEveryClockShowsTheSameMoment()
    {
        // Arrange
        var queue = new SimulationQueue(_start);
        var clock = new SimulationClock(queue.Clock);
        var late = new SimulationClock(queue.Clock, TimeSpan.FromSeconds(-3));
        var ticks = 0;
        using var timer = queue.Clock.CreateTimer(_ => ticks++, null, TimeSpan.FromDays(1), TimeSpan.FromDays(1));
        var delay = new TaskCompletionSource().Task.WaitAsync(TimeSpan.FromDays(7), queue.Clock, TestContext.Current.CancellationToken);

        // Act
        await queue.RunUntilAsync(_start.AddDays(6), TestContext.Current.CancellationToken);
        var isDoneEarly = delay.IsCompleted;
        await queue.RunUntilAsync(_start.AddDays(7), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<TimeoutException>(() => delay);

        // Assert
        Assert.False(isDoneEarly);
        Assert.Equal(7, ticks);
        Assert.Equal(queue.Clock.GetUtcNow().UtcDateTime, clock.UtcNow);
        Assert.Equal(DateTimeKind.Utc, clock.UtcNow.Kind);
        Assert.Equal(clock.UtcNow.AddSeconds(-3), late.UtcNow);
        Assert.Equal(TimeSpan.FromDays(7), queue.Clock.GetElapsedTime(_start.UtcTicks));
    }

    [Fact]
    public void TheKit_KnowsNothingOfThisRepository()
    {
        // Act
        var references = typeof(SimulationKit).Assembly.GetReferencedAssemblies().Select(assembly => assembly.Name);

        // Assert: any project can take it, and it can't borrow a rule from what it tests.
        Assert.All(references, name => Assert.StartsWith("System", name, StringComparison.Ordinal));
    }
}
