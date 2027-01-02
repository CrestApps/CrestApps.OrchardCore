namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Time that moves only when the simulation moves it. A timer, and so a <c>Task.Delay</c> given this provider, is an event
/// of the queue.
/// </summary>
public sealed class VirtualClock : TimeProvider
{
    private readonly SimulationQueue _queue;
    private DateTimeOffset _now;

    internal VirtualClock(SimulationQueue queue, DateTimeOffset start)
    {
        _queue = queue;
        _now = start.ToUniversalTime();
    }

    /// <inheritdoc/>
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    /// <inheritdoc/>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow()
        => _now;

    /// <inheritdoc/>
    public override long GetTimestamp()
        => _now.UtcTicks;

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);

        var timer = new VirtualTimer(_queue, callback, state);
        timer.Change(dueTime, period);

        return timer;
    }

    internal void MoveTo(DateTimeOffset moment)
    {
        if (moment > _now)
        {
            _now = moment;
        }
    }

    private sealed class VirtualTimer(SimulationQueue queue, TimerCallback callback, object state) : ITimer
    {
        private SimulationEvent _next;
        private TimeSpan _period;
        private bool _isDisposed;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (_isDisposed)
            {
                return false;
            }

            _next?.Cancel();
            _next = null;
            _period = period;

            if (dueTime != Timeout.InfiniteTimeSpan)
            {
                _next = queue.Schedule(dueTime, "timer", Fire);
            }

            return true;
        }

        public void Dispose()
        {
            _isDisposed = true;
            _next?.Cancel();
        }

        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }

        private void Fire()
        {
            _next = _period > TimeSpan.Zero ? queue.Schedule(_period, "timer", Fire) : null;
            callback(state);
        }
    }
}
