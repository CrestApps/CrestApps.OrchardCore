using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

public sealed class SimulationClockTests
{
    [Fact]
    public void Clock_CanRunStopAndMove()
    {
        var source = new TestTimeProvider();
        var start = new DateTimeOffset(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
        var clock = new SimulationClock(start, source);

        source.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(start.UtcDateTime, clock.UtcNow);

        clock.Start();
        source.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(start.AddMinutes(2).UtcDateTime, clock.UtcNow);

        clock.Advance(TimeSpan.FromDays(30));
        clock.Stop();
        source.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(start.AddDays(30).AddMinutes(2).UtcDateTime, clock.UtcNow);

        clock.Start();
        source.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(start.AddDays(30).AddMinutes(6).UtcDateTime, clock.UtcNow);
    }

    [Fact]
    public void Clock_ConvertsStartToUtc()
    {
        var start = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.FromHours(-6));
        var clock = new SimulationClock(start);

        Assert.Equal(new DateTime(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc), clock.UtcNow);
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _timestamp;

        public void Advance(TimeSpan duration) => _timestamp += duration.Ticks;
    }
}
