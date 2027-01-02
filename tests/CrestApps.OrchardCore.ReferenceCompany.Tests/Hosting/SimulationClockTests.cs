using System.Globalization;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests.Hosting;

public sealed class SimulationClockTests
{
    private static readonly DateTime _start = new(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StartingAt_LocalTime_IsTheSameMomentInUtc()
    {
        var clock = SimulationClock.StartingAt(new DateTime(2026, 12, 7, 9, 0, 0), "America/Chicago");

        Assert.Equal(DateTimeKind.Utc, clock.UtcNow.Kind);
        Assert.InRange(clock.UtcNow, _start, _start.AddMinutes(1));
    }

    [Fact]
    public void UtcNow_WhenTheClockRuns_MovesWithTheTimeThatPasses()
    {
        var source = new PassingTime();
        var clock = SimulationClock.StartingAt(_start, source);

        source.Pass(TimeSpan.FromMinutes(3));

        Assert.Equal(_start.AddMinutes(3), clock.UtcNow);
        Assert.Equal(_start.AddMinutes(3), clock.TimeProvider.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public void Stop_ThenRun_LeavesOutTheTimeInBetween()
    {
        var source = new PassingTime();
        var clock = SimulationClock.StartingAt(_start, source);
        source.Pass(TimeSpan.FromMinutes(1));

        clock.Stop();
        source.Pass(TimeSpan.FromHours(1));
        Assert.True(clock.Stands);
        Assert.Equal(_start.AddMinutes(1), clock.UtcNow);

        clock.Run();
        source.Pass(TimeSpan.FromMinutes(1));

        Assert.Equal(_start.AddMinutes(2), clock.UtcNow);
    }

    [Fact]
    public void AdvanceAndMoveTo_MoveTheClock_AndItRunsOnFromThere()
    {
        var source = new PassingTime();
        var clock = SimulationClock.StartingAt(_start, source);

        clock.Advance(TimeSpan.FromDays(30));
        Assert.Equal(_start.AddDays(30), clock.UtcNow);

        clock.MoveTo(_start);
        source.Pass(TimeSpan.FromSeconds(5));
        Assert.Equal(_start.AddSeconds(5), clock.UtcNow);
    }

    private sealed class PassingTime : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _timestamp;

        public void Pass(TimeSpan time) => _timestamp += time.Ticks;
    }

    [Theory]
    [InlineData("2026-11-01T01:30", "2026-11-01T06:30")]
    [InlineData("2026-03-08T02:30", "2026-03-08T08:30")]
    public void ToUtc_WhenTheClocksChange_DoesWhatTheProductDoes(string local, string utc)
        => Assert.Equal(DateTime.Parse(utc, CultureInfo.InvariantCulture), SimulationClock.ToUtc(DateTime.Parse(local, CultureInfo.InvariantCulture), "America/Chicago"));
}
