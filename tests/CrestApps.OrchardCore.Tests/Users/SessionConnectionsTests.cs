using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Users;

/// <summary>
/// A session's live connections close when it ends: at its idle or absolute limit, or when the person signs out.
/// </summary>
public sealed class SessionConnectionsTests
{
    private static readonly DateTimeOffset _start = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly SessionPolicySettings _settings = new() { IdleMinutes = 30, AbsoluteHours = 12 };

    [Fact]
    public void IdleSession_ClosesItsConnections()
    {
        // Arrange
        var time = new TestTime(_start);
        using var connections = new SessionConnections(time);
        var closed = new List<string>();
        connections.Add(Session("ana", _start), "page", () => closed.Add("page"));
        connections.Add(Session("ana", _start), "phone", () => closed.Add("phone"));

        // Act
        time.Advance(TimeSpan.FromMinutes(30));
        var atTheLimit = closed.ToArray();
        time.Advance(TimeSpan.FromSeconds(1));

        // Assert
        Assert.Empty(atTheLimit);
        Assert.Equal(["page", "phone"], closed);
    }

    [Fact]
    public void Activity_KeepsTheConnectionsOpen_UntilTheAbsoluteLimit()
    {
        // Arrange
        var time = new TestTime(_start);
        using var connections = new SessionConnections(time);
        var closed = 0;
        connections.Add(Session("ana", _start), "page", () => closed++);

        // Act: active every 20 minutes for 12 hours.
        for (var passed = TimeSpan.FromMinutes(20); passed <= TimeSpan.FromHours(12); passed += TimeSpan.FromMinutes(20))
        {
            time.Advance(TimeSpan.FromMinutes(20));
            connections.Touch(Session("ana", _start) with { LastSeen = _start + passed });
        }

        var beforeTheLimit = closed;
        time.Advance(TimeSpan.FromSeconds(1));

        // Assert
        Assert.Equal(0, beforeTheLimit);
        Assert.Equal(1, closed);
    }

    [Fact]
    public void ACall_KeepsTheConnectionsOpen_AndTheIdleTimeStartsWhenItEnds()
    {
        // Arrange: a call from minute 10 to minute 95, and nothing else.
        var time = new TestTime(_start);
        DateTimeOffset? callEnded = null;
        using var connections = new SessionConnections(time, _ => Task.FromResult<DateTimeOffset?>(callEnded ?? time.GetUtcNow()));
        var closed = 0;
        connections.Add(Session("ana", _start), "page", () => closed++);

        // Act
        time.Advance(TimeSpan.FromMinutes(95));
        var duringTheCall = closed;
        callEnded = time.GetUtcNow();
        time.Advance(TimeSpan.FromMinutes(30));
        var atTheLimit = closed;
        time.Advance(TimeSpan.FromSeconds(1));

        // Assert
        Assert.Equal(0, duringTheCall);
        Assert.Equal(0, atTheLimit);
        Assert.Equal(1, closed);
        Assert.Equal(0, time.PendingTimers);
    }

    [Fact]
    public void ACall_DoesNotOutlastTheAbsoluteLimit()
    {
        // Arrange
        var time = new TestTime(_start);
        using var connections = new SessionConnections(time, _ => Task.FromResult<DateTimeOffset?>(time.GetUtcNow()));
        var closed = 0;
        connections.Add(Session("ana", _start), "page", () => closed++);

        // Act
        time.Advance(TimeSpan.FromHours(12));
        var atTheLimit = closed;
        time.Advance(TimeSpan.FromSeconds(1));

        // Assert
        Assert.Equal(0, atTheLimit);
        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task ASessionThatEndsWhileTheCallIsLookedUp_ClosesItsConnectionsOnce()
    {
        // Arrange
        var time = new TestTime(_start);
        var answer = new TaskCompletionSource<DateTimeOffset?>();
        using var connections = new SessionConnections(time, _ => answer.Task);
        var closed = 0;
        connections.Add(Session("ana", _start), "page", () => closed++);

        // Act: the person signs out while the provider is asked.
        time.Advance(TimeSpan.FromMinutes(31));
        connections.End(Session("ana", _start));
        answer.SetResult(time.GetUtcNow());
        await Task.Yield();

        // Assert
        Assert.Equal(1, closed);
        Assert.Equal(0, time.PendingTimers);
    }

    [Fact]
    public void SigningOut_ClosesThatSessionOnly()
    {
        // Arrange: the same person signed in on two devices, and somebody else.
        var time = new TestTime(_start);
        using var connections = new SessionConnections(time);
        var closed = new List<string>();
        connections.Add(Session("ana", _start), "laptop", () => closed.Add("laptop"));
        connections.Add(Session("ana", _start.AddMinutes(-5)), "phone", () => closed.Add("phone"));
        connections.Add(Session("ben", _start), "ben", () => closed.Add("ben"));

        // Act
        connections.End(Session("ana", _start));

        // Assert
        Assert.Equal(["laptop"], closed);
    }

    [Fact]
    public void ClosedConnection_IsForgotten()
    {
        // Arrange
        var time = new TestTime(_start);
        using var connections = new SessionConnections(time);
        var closed = 0;
        connections.Add(Session("ana", _start), "page", () => closed++);

        // Act
        connections.Remove(Session("ana", _start), "page");
        time.Advance(TimeSpan.FromHours(1));

        // Assert
        Assert.Equal(0, closed);
        Assert.Equal(0, time.PendingTimers);
    }

    [Fact]
    public void End_NamesTheConnections_UntilTheirHubFinishedWithThem()
    {
        // Arrange: idle, so both were told to close, and the hub finished with one of them.
        var time = new TestTime(_start);
        using var connections = new SessionConnections(time);
        connections.Add(Session("ana", _start), "page", () => { });
        connections.Add(Session("ana", _start), "phone", () => { });
        time.Advance(TimeSpan.FromMinutes(31));
        connections.Remove(Session("ana", _start), "phone");

        // Act
        var closing = connections.End(Session("ana", _start));
        connections.Remove(Session("ana", _start), "page");
        var closed = connections.End(Session("ana", _start));

        // Assert
        Assert.Equal(["page"], closing);
        Assert.Empty(closed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(30)]
    public void Evaluate_KeepsSomebodyWhoIsReportedActiveEvery15Seconds(int idleMinutes)
    {
        // Arrange
        var settings = new SessionPolicySettings { IdleMinutes = idleMinutes };
        var lastSeen = _start;

        // Act & Assert: for twice the limit, each report a second late.
        for (var now = _start; now < _start.AddMinutes(2 * idleMinutes); now = now.AddSeconds(16))
        {
            var decision = SessionPolicy.Evaluate(settings, now, _start, lastSeen);

            Assert.NotEqual(SessionPolicyDecision.Idle, decision);

            if (decision == SessionPolicyDecision.Touch)
            {
                lastSeen = now;
            }
        }
    }

    [Theory]
    [InlineData(30, 12, 0, 30)]
    [InlineData(30, 1, 45, 60)]
    [InlineData(0, 1, 45, 60)]
    [InlineData(30, 0, 45, 75)]
    [InlineData(0, 0, 45, null)]
    public void GetEnd_IsTheNearestLimit(int idleMinutes, int absoluteHours, int lastSeenMinute, int? expectedMinute)
    {
        // Act
        var end = SessionPolicy.GetEnd(new SessionPolicySettings { IdleMinutes = idleMinutes, AbsoluteHours = absoluteHours }, _start, _start.AddMinutes(lastSeenMinute));

        // Assert
        Assert.Equal(expectedMinute is { } minute ? _start.AddMinutes(minute) : null, end);
    }

    private static SignedInSession Session(string userId, DateTimeOffset signedIn) => new(userId, signedIn, signedIn, _settings);

    // Time that moves only when the test moves it, firing the timers that fall due on the way.
    private sealed class TestTime(DateTimeOffset now) : TimeProvider
    {
        private readonly List<TestTimer> _timers = [];
        private DateTimeOffset _now = now;

        public int PendingTimers => _timers.Count(timer => timer.Due is not null);

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new TestTimer(this, () => callback(state));
            timer.Change(dueTime, period);
            _timers.Add(timer);

            return timer;
        }

        public void Advance(TimeSpan by)
        {
            var target = _now + by;

            while (_timers.Where(timer => timer.Due <= target).MinBy(timer => timer.Due) is { } next)
            {
                _now = next.Due.Value;
                next.Fire();
            }

            _now = target;
        }

        private sealed class TestTimer(TestTime time, Action callback) : ITimer
        {
            public DateTimeOffset? Due { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : time._now + dueTime;

                return true;
            }

            public void Fire()
            {
                Due = null;
                callback();
            }

            public void Dispose() => Due = null;

            public ValueTask DisposeAsync()
            {
                Dispose();

                return ValueTask.CompletedTask;
            }
        }
    }
}
